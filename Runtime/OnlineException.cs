using System;

namespace OnlineKit
{
    public enum OnlineError
    {
        /// <summary>The server could not be reached. Show "check your connection".</summary>
        Offline,
        /// <summary>The session is over. Show the login screen.</summary>
        LoginNeeded,
        /// <summary>The server said no, for example "Not enough coins". Message holds the reason.</summary>
        Rejected,
        /// <summary>The server has a problem or sent something unreadable.</summary>
        ServerProblem
    }

    public class OnlineException : Exception
    {
        public OnlineError Error { get; }
        public int StatusCode { get; }

        public OnlineException(OnlineError error, string message, int statusCode = 0) : base(message)
        {
            Error = error;
            StatusCode = statusCode;
        }
    }
}
