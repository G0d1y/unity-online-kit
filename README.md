# Online Kit for Unity

Accounts, coins, a shop and a leaderboard for your Unity game, in a few lines of C#.
It talks to [Open Game Backend](https://github.com/G0d1y/game-backend-api), a server you run yourself.

```csharp
var online = new OnlineClient("https://api.my-game.com");

await online.LoginAsync("ali", "secret-password");
await online.BuyAsync("golden-dice");
Profile me = await online.GetProfileAsync();
Debug.Log(me.coins);
```

![The demo that comes with the package](Documentation~/demo.png)

## What it takes care of

- **The player stays logged in.** After a restart `IsLoggedIn` is already true, and old sessions are renewed in the background.
- **Bad internet.** Requests are tried again after 1 and 3 seconds, then you get one clear error.
- **No double purchases.** Every purchase has an id. Pressing the button ten times, or losing the connection halfway, still pays once.
- **Clear errors.** Every failure is an `OnlineException` with one of four kinds:

| `Error` | What to show |
|---|---|
| `Offline` | "Check your connection" |
| `LoginNeeded` | The login screen |
| `Rejected` | `Message`, for example "Not enough coins" |
| `ServerProblem` | "Try again later" |

## Install

1. Start the server, see [Open Game Backend](https://github.com/G0d1y/game-backend-api).
2. In Unity 6 or newer open **Window > Package Manager > + > Install package from git URL** and enter
   `https://github.com/G0d1y/unity-online-kit.git`
3. In the same window open **Online Kit > Samples** and import **Demo**.
4. Open the `Demo` scene and press Play.

Unity blocks plain `http://` addresses. To test with a server on your own computer, set
**Project Settings > Player > Allow downloads over HTTP** to **Allowed in development builds**. Use `https://` for real players.

## Methods

| Method | What it does |
|---|---|
| `RegisterAsync`, `LoginAsync`, `Logout` | Username and password |
| `SendPhoneCodeAsync`, `LoginWithPhoneAsync` | Login with a code by SMS |
| `GetProfileAsync`, `GetRankAsync`, `GetItemsAsync` | The logged-in player |
| `GetCoinHistoryAsync` | Why the balance is what it is, 20 lines per page |
| `GetShopAsync`, `BuyAsync` | Shop |
| `GetLeaderboardAsync` | Top 50 |

There is no method that gives coins, on purpose. A game on a phone can be changed by its owner, so only your game server may do that.

## Good to know

- Call everything from the main thread, like the rest of Unity.
- The session is kept in `PlayerPrefs`, which is not encrypted. If your game needs more, write your own `ISessionStore`.
- If the connection drops exactly while a session is being renewed, the player may have to log in again.

## Tests

`Tests/Editor` uses a fake server, so it runs without internet. To also test against a real one, set the environment variable
`ONLINE_KIT_SERVER` to its address before you open Unity. They run on a developer's computer and not on GitHub, because Unity needs a licence there.

Built with the help of AI (Claude Code).

Licence: [MIT](LICENSE.md).
