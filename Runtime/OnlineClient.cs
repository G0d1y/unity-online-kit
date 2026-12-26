using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OnlineKit
{
    /// <summary>
    /// The one class a game talks to. Make one and keep it for the whole game.
    /// Every method throws <see cref="OnlineException"/> when it fails.
    /// </summary>
    public class OnlineClient
    {
        private static readonly TimeSpan[] RetryDelays = { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3) };

        private readonly string _server;
        private readonly ITransport _transport;
        private readonly ISessionStore _store;
        private readonly Func<TimeSpan, CancellationToken, Task> _wait;

        // One id per unfinished purchase. It is reused until the server gives a clear answer, so nothing is paid twice.
        private readonly Dictionary<string, string> _purchaseIds = new();
        private readonly Dictionary<string, Task> _runningPurchases = new();

        private string _accessToken;
        private string _refreshToken;
        private Task _runningRefresh;

        public bool IsLoggedIn => _refreshToken != null;

        /// <param name="server">For example https://api.my-game.com</param>
        public OnlineClient(string server, ITransport transport = null, ISessionStore store = null,
            Func<TimeSpan, CancellationToken, Task> wait = null)
        {
            _server = server.TrimEnd('/');
            _transport = transport ?? new UnityTransport();
            _store = store ?? new PlayerPrefsSessionStore();
            _wait = wait ?? Task.Delay;
            string saved = _store.Load();
            _refreshToken = string.IsNullOrEmpty(saved) ? null : saved;
        }

        // ---- Account

        public async Task RegisterAsync(string username, string password, CancellationToken cancel = default)
        {
            var body = JsonUtility.ToJson(new Credentials { username = username, password = password });
            Check(await _transport.SendAsync("POST", _server + "/api/auth/register", body, null, cancel));
            await LoginAsync(username, password, cancel);
        }

        public Task LoginAsync(string username, string password, CancellationToken cancel = default) =>
            StartSessionAsync("/api/auth/login", new Credentials { username = username, password = password }, cancel);

        public async Task SendPhoneCodeAsync(string phone, CancellationToken cancel = default) =>
            Check(await _transport.SendAsync("POST", _server + "/api/auth/phone/code",
                JsonUtility.ToJson(new PhoneCode { phone = phone }), null, cancel));

        public Task LoginWithPhoneAsync(string phone, string code, CancellationToken cancel = default) =>
            StartSessionAsync("/api/auth/phone/login", new PhoneCode { phone = phone, code = code }, cancel);

        public void Logout()
        {
            _accessToken = _refreshToken = null;
            _purchaseIds.Clear();
            _store.Clear();
        }

        // ---- Player

        public async Task<Profile> GetProfileAsync(CancellationToken cancel = default) =>
            Read<Profile>(await AskAsync("GET", "/api/me", null, cancel));

        public async Task<PlayerRank> GetRankAsync(CancellationToken cancel = default) =>
            Read<PlayerRank>(await AskAsync("GET", "/api/me/rank", null, cancel));

        public async Task<string[]> GetItemsAsync(CancellationToken cancel = default) =>
            ReadList<string>(await AskAsync("GET", "/api/me/items", null, cancel));

        /// <summary>Newest first, 20 per page. For the next page, pass the id of the last line you got.</summary>
        public async Task<CoinLine[]> GetCoinHistoryAsync(int before = int.MaxValue, CancellationToken cancel = default) =>
            ReadList<CoinLine>(await AskAsync("GET", "/api/me/coins?before=" + before, null, cancel));

        // ---- Shop and leaderboard

        public async Task<ShopItem[]> GetShopAsync(CancellationToken cancel = default) =>
            ReadList<ShopItem>(await AskAsync("GET", "/api/shop", null, cancel, login: false));

        public async Task<LeaderboardRow[]> GetLeaderboardAsync(CancellationToken cancel = default) =>
            ReadList<LeaderboardRow>(await AskAsync("GET", "/api/leaderboard", null, cancel, login: false));

        /// <summary>Pressing "buy" many times while one purchase is running still makes one purchase.</summary>
        public async Task BuyAsync(string itemId, CancellationToken cancel = default)
        {
            if (!_runningPurchases.TryGetValue(itemId, out var purchase))
                _runningPurchases[itemId] = purchase = BuyOnceAsync(itemId, cancel);
            try { await purchase; }
            finally { _runningPurchases.Remove(itemId); }
        }

        private async Task BuyOnceAsync(string itemId, CancellationToken cancel)
        {
            if (!_purchaseIds.TryGetValue(itemId, out string id))
                _purchaseIds[itemId] = id = Guid.NewGuid().ToString();
            try
            {
                await AskAsync("POST", $"/api/shop/{Uri.EscapeDataString(itemId)}/buy",
                    JsonUtility.ToJson(new Purchase { requestId = id }), cancel);
                _purchaseIds.Remove(itemId);
            }
            catch (OnlineException e) when (e.Error == OnlineError.Rejected)
            {
                _purchaseIds.Remove(itemId);
                throw;
            }
        }

        // ---- Requests

        // Only for requests that are safe to send twice: reading, or a purchase with its id.
        private async Task<string> AskAsync(string method, string path, string json, CancellationToken cancel, bool login = true)
        {
            if (login && !IsLoggedIn) throw new OnlineException(OnlineError.LoginNeeded, "Log in first");
            if (login && _accessToken == null) await RefreshAsync(cancel);

            string token = login ? _accessToken : null;
            var answer = await SendWithRetryAsync(method, path, json, token, cancel);
            if (login && answer.Status == 401)
            {
                // Another request may already have renewed the session while this one was on its way.
                if (_accessToken == token) await RefreshAsync(cancel);
                answer = await SendWithRetryAsync(method, path, json, _accessToken, cancel);
            }
            Check(answer);
            return answer.Body;
        }

        private async Task<HttpAnswer> SendWithRetryAsync(string method, string path, string json, string token, CancellationToken cancel)
        {
            for (int attempt = 0; ; attempt++)
            {
                var answer = await _transport.SendAsync(method, _server + path, json, token, cancel);
                bool worthRetrying = answer.Status == 0 || answer.Status >= 500;
                if (!worthRetrying || attempt == RetryDelays.Length) return answer;
                await _wait(RetryDelays[attempt], cancel);
            }
        }

        // A refresh token works once, so requests that fail together must share one refresh.
        private async Task RefreshAsync(CancellationToken cancel)
        {
            _runningRefresh ??= RefreshOnceAsync();
            var refresh = _runningRefresh;
            try { await refresh; }
            finally { if (_runningRefresh == refresh) _runningRefresh = null; }
            cancel.ThrowIfCancellationRequested();
        }

        private async Task RefreshOnceAsync()
        {
            if (_refreshToken == null) throw new OnlineException(OnlineError.LoginNeeded, "Log in first");
            var answer = await _transport.SendAsync("POST", _server + "/api/auth/refresh",
                JsonUtility.ToJson(new Refresh { refreshToken = _refreshToken }), null, CancellationToken.None);
            if (answer.Status == 401) Logout();
            Check(answer);
            SaveSession(answer.Body);
        }

        private async Task StartSessionAsync(string path, object body, CancellationToken cancel)
        {
            var answer = await _transport.SendAsync("POST", _server + path, JsonUtility.ToJson(body), null, cancel);
            // Here 401 means a wrong password or code, not an old session.
            if (answer.Status == 401) throw new OnlineException(OnlineError.Rejected, Reason(answer), 401);
            Check(answer);
            Logout();
            SaveSession(answer.Body);
        }

        private void SaveSession(string body)
        {
            var tokens = Read<Tokens>(body);
            if (string.IsNullOrEmpty(tokens.accessToken) || string.IsNullOrEmpty(tokens.refreshToken))
                throw new OnlineException(OnlineError.ServerProblem, "The server sent an incomplete session");
            _accessToken = tokens.accessToken;
            _refreshToken = tokens.refreshToken;
            _store.Save(_refreshToken);
        }

        // ---- Answers

        private static void Check(HttpAnswer answer)
        {
            if (answer.Status is >= 200 and < 300) return;
            throw answer.Status switch
            {
                0 => new OnlineException(OnlineError.Offline, "The server could not be reached"),
                401 => new OnlineException(OnlineError.LoginNeeded, Reason(answer), 401),
                >= 400 and < 500 => new OnlineException(OnlineError.Rejected, Reason(answer), answer.Status),
                _ => new OnlineException(OnlineError.ServerProblem, "The server has a problem", answer.Status)
            };
        }

        private static string Reason(HttpAnswer answer)
        {
            try
            {
                string title = JsonUtility.FromJson<Problem>(answer.Body)?.title;
                if (!string.IsNullOrEmpty(title)) return title;
            }
            catch (ArgumentException) { }
            return "The server refused the request (" + answer.Status + ")";
        }

        private static T Read<T>(string json) where T : class
        {
            try
            {
                if (JsonUtility.FromJson<T>(json) is { } value) return value;
            }
            catch (ArgumentException) { }
            throw new OnlineException(OnlineError.ServerProblem, "The server sent an unreadable answer");
        }

        // JsonUtility cannot read a list at the top level, so it is wrapped first.
        private static T[] ReadList<T>(string json) =>
            Read<ListOf<T>>("{\"items\":" + json + "}").items
            ?? throw new OnlineException(OnlineError.ServerProblem, "The server sent an unreadable answer");

        [Serializable] private class Credentials { public string username; public string password; }
        [Serializable] private class PhoneCode { public string phone; public string code; }
        [Serializable] private class Refresh { public string refreshToken; }
        [Serializable] private class Purchase { public string requestId; }
        [Serializable] private class Tokens { public string accessToken; public string refreshToken; }
        [Serializable] private class Problem { public string title; }
        [Serializable] private class ListOf<T> { public T[] items; }
    }
}
