using UnityEngine;

namespace OnlineKit
{
    /// <summary>Keeps the refresh token between runs of the game.</summary>
    public interface ISessionStore
    {
        string Load();
        void Save(string refreshToken);
        void Clear();
    }

    /// <summary>
    /// PlayerPrefs is not encrypted: someone with full access to the device can read the token.
    /// Write your own ISessionStore on top of Keychain or Keystore if your game needs more.
    /// </summary>
    public class PlayerPrefsSessionStore : ISessionStore
    {
        private const string Key = "OnlineKit.RefreshToken";

        public string Load() => PlayerPrefs.GetString(Key, null);

        public void Save(string refreshToken)
        {
            PlayerPrefs.SetString(Key, refreshToken);
            PlayerPrefs.Save();
        }

        public void Clear()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
    }
}
