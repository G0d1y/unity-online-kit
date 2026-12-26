using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OnlineKit.Tests
{
    public class FakeServer : ITransport
    {
        public readonly List<(string method, string path, string json, string token)> Calls = new();
        public Func<string, string, string, HttpAnswer> Answer = (_, _, _) => new HttpAnswer(200, "{}");
        public Task Hold = Task.CompletedTask;

        public async Task<HttpAnswer> SendAsync(string method, string url, string json, string token, CancellationToken cancel)
        {
            string path = new Uri(url).AbsolutePath;
            Calls.Add((method, path, json, token));
            await Hold;
            return Answer(path, json, token);
        }
    }

    public class MemoryStore : ISessionStore
    {
        public string Token;
        public string Load() => Token;
        public void Save(string refreshToken) => Token = refreshToken;
        public void Clear() => Token = null;
    }
}
