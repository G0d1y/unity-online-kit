using System;

namespace OnlineKit
{
    [Serializable]
    public class Profile
    {
        public int id;
        public string username;
        public int coins;
    }

    [Serializable]
    public class ShopItem
    {
        public string id;
        public string name;
        public int price;
    }

    [Serializable]
    public class CoinLine
    {
        public int id;
        public int amount;
        public string reason;
        public string createdAt;
    }

    [Serializable]
    public class LeaderboardRow
    {
        public int rank;
        public string username;
        public long score;
    }

    [Serializable]
    public class PlayerRank
    {
        public int rank;
        public long score;
    }
}
