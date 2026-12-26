using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace OnlineKit
{
    /// <summary>Status 0 means that no answer arrived.</summary>
    public readonly struct HttpAnswer
    {
        public readonly int Status;
        public readonly string Body;

        public HttpAnswer(int status, string body)
        {
            Status = status;
            Body = body;
        }
    }

    /// <summary>Sends one request. Tests replace it with a fake server.</summary>
    public interface ITransport
    {
        Task<HttpAnswer> SendAsync(string method, string url, string json, string token, CancellationToken cancel);
    }

    /// <summary>Must be used from Unity's main thread, like all of UnityWebRequest.</summary>
    public class UnityTransport : ITransport
    {
        private const int TimeoutSeconds = 10;

        public async Task<HttpAnswer> SendAsync(string method, string url, string json, string token, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            using var request = new UnityWebRequest(url, method, new DownloadHandlerBuffer(), null);
            request.timeout = TimeoutSeconds;
            if (json != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (token != null) request.SetRequestHeader("Authorization", "Bearer " + token);

            var done = new TaskCompletionSource<bool>();
            request.SendWebRequest().completed += _ => done.TrySetResult(true);
            using (cancel.Register(request.Abort)) await done.Task;
            cancel.ThrowIfCancellationRequested();

            bool answered = request.result is UnityWebRequest.Result.Success or UnityWebRequest.Result.ProtocolError;
            return new HttpAnswer(answered ? (int)request.responseCode : 0, answered ? request.downloadHandler.text : "");
        }
    }
}
