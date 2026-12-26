using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;

namespace OnlineKit.Tests
{
    public class OnlineClientTests
    {
        private const string Session = "{\"accessToken\":\"new\",\"refreshToken\":\"r2\"}";
        private const string Ali = "{\"id\":1,\"username\":\"ali\",\"coins\":100}";

        private FakeServer _server;
        private MemoryStore _store;
        private List<TimeSpan> _waits;

        [SetUp]
        public void SetUp()
        {
            _server = new FakeServer();
            _store = new MemoryStore();
            _waits = new List<TimeSpan>();
        }

        private OnlineClient Client() => new("http://game.test", _server, _store, (time, _) =>
        {
            _waits.Add(time);
            return Task.CompletedTask;
        });

        private static async Task<OnlineException> Fails(Task task)
        {
            try { await task; }
            catch (OnlineException e) { return e; }
            Assert.Fail("Expected an OnlineException");
            return null;
        }

        [Test]
        public async Task Player_stays_logged_in_after_the_game_restarts()
        {
            _server.Answer = (path, _, _) => new HttpAnswer(200, path == "/api/me" ? Ali : Session);
            await Client().LoginAsync("ali", "mench1234");

            var afterRestart = Client();

            Assert.IsTrue(afterRestart.IsLoggedIn);
            Assert.AreEqual("ali", (await afterRestart.GetProfileAsync()).username);
        }

        [Test]
        public async Task Old_session_is_renewed_once_for_requests_that_fail_together()
        {
            _store.Token = "r1";
            string valid = "old";
            _server.Answer = (path, _, token) =>
            {
                if (path == "/api/auth/refresh")
                    return new HttpAnswer(200, valid == "old" ? "{\"accessToken\":\"old\",\"refreshToken\":\"r1\"}" : Session);
                return token == valid ? new HttpAnswer(200, Ali) : new HttpAnswer(401, "");
            };
            var client = Client();
            await client.GetProfileAsync();
            valid = "new";
            _server.Calls.Clear();

            var profiles = await Task.WhenAll(client.GetProfileAsync(), client.GetProfileAsync(), client.GetProfileAsync());

            Assert.IsTrue(profiles.All(p => p.username == "ali"));
            Assert.AreEqual(1, _server.Calls.Count(c => c.path == "/api/auth/refresh"));
            Assert.AreEqual("r2", _store.Token);
        }

        [Test]
        public async Task Dead_session_asks_for_login()
        {
            _store.Token = "r1";
            _server.Answer = (_, _, _) => new HttpAnswer(401, "");
            var client = Client();

            var error = await Fails(client.GetProfileAsync());

            Assert.AreEqual(OnlineError.LoginNeeded, error.Error);
            Assert.IsFalse(client.IsLoggedIn);
            Assert.IsNull(_store.Token);
        }

        [Test]
        public async Task Being_offline_keeps_the_session_and_gives_a_clear_error()
        {
            _server.Answer = (path, _, _) => path == "/api/auth/login" ? new HttpAnswer(200, Session) : new HttpAnswer(0, "");
            var client = Client();
            await client.LoginAsync("ali", "mench1234");

            var error = await Fails(client.GetProfileAsync());

            Assert.AreEqual(OnlineError.Offline, error.Error);
            Assert.AreEqual(2, _waits.Count);
            Assert.Greater(_waits[1], _waits[0]);
            Assert.IsTrue(client.IsLoggedIn);
        }

        [Test]
        public async Task Pressing_buy_many_times_sends_one_purchase()
        {
            _server.Answer = (path, _, _) => new HttpAnswer(200, Session);
            var client = Client();
            await client.LoginAsync("ali", "mench1234");
            var hold = new TaskCompletionSource<bool>();
            _server.Hold = hold.Task;
            _server.Calls.Clear();

            var presses = Enumerable.Range(0, 5).Select(_ => client.BuyAsync("golden-dice")).ToArray();
            hold.SetResult(true);
            await Task.WhenAll(presses);

            Assert.AreEqual(1, _server.Calls.Count);
        }

        [Test]
        public async Task Purchase_after_a_lost_connection_keeps_its_id_and_the_next_purchase_gets_a_new_one()
        {
            bool online = false;
            _server.Answer = (path, _, _) => path == "/api/auth/login" ? new HttpAnswer(200, Session) : new HttpAnswer(online ? 204 : 0, "");
            var client = Client();
            await client.LoginAsync("ali", "mench1234");
            _server.Calls.Clear();

            await Fails(client.BuyAsync("golden-dice"));
            online = true;
            await client.BuyAsync("golden-dice");
            await client.BuyAsync("golden-dice");

            var ids = _server.Calls.Select(c => c.json).ToList();
            Assert.AreEqual(5, ids.Count);
            Assert.AreEqual(1, ids.Take(4).Distinct().Count());
            Assert.AreNotEqual(ids[3], ids[4]);
        }

        [Test]
        public async Task Refusal_shows_the_reason_and_is_not_repeated()
        {
            _server.Answer = (path, _, _) => path == "/api/auth/login"
                ? new HttpAnswer(200, Session)
                : new HttpAnswer(409, "{\"title\":\"Not enough coins\"}");
            var client = Client();
            await client.LoginAsync("ali", "mench1234");

            var error = await Fails(client.BuyAsync("golden-dice"));

            Assert.AreEqual(OnlineError.Rejected, error.Error);
            Assert.AreEqual("Not enough coins", error.Message);
            Assert.IsEmpty(_waits);
        }

        [TestCase("")]
        [TestCase("<html>")]
        [TestCase("{\"id\":")]
        public async Task Broken_answer_becomes_a_clear_error(string body)
        {
            _server.Answer = (_, _, _) => new HttpAnswer(200, body);

            var error = await Fails(Client().GetShopAsync());

            Assert.AreEqual(OnlineError.ServerProblem, error.Error);
        }
    }

    /// <summary>Runs against a real Open Game Backend. Skipped unless ONLINE_KIT_SERVER holds its address.</summary>
    public class RealServerTests
    {
        [Test]
        public async Task Whole_player_story_works()
        {
            string server = Environment.GetEnvironmentVariable("ONLINE_KIT_SERVER");
            if (string.IsNullOrEmpty(server)) Assert.Ignore("ONLINE_KIT_SERVER is not set");
            var store = new MemoryStore();
            var client = new OnlineClient(server, store: store);

            await client.RegisterAsync("kit_" + Guid.NewGuid().ToString("N")[..10], "mench1234");
            var shop = await client.GetShopAsync();
            await Task.WhenAll(client.BuyAsync("golden-dice"), client.BuyAsync("golden-dice"));

            var afterRestart = new OnlineClient(server, store: store);
            Assert.IsNotEmpty(shop);
            Assert.AreEqual(0, (await afterRestart.GetProfileAsync()).coins);
            Assert.AreEqual(new[] { "golden-dice" }, await afterRestart.GetItemsAsync());
            Assert.AreEqual(2, (await afterRestart.GetCoinHistoryAsync()).Length);
            Assert.Greater((await afterRestart.GetRankAsync()).rank, 0);
            Assert.IsNotEmpty(await afterRestart.GetLeaderboardAsync());
        }
    }
}
