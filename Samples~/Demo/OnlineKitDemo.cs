using System;
using System.Threading.Tasks;
using OnlineKit;
using UnityEngine;

/// <summary>Everything the kit does, on one screen. Copy the parts you need.</summary>
public class OnlineKitDemo : MonoBehaviour
{
    [SerializeField] private string server = "http://localhost:5031";

    private OnlineClient _client;
    private string _username = "", _password = "", _message = "";
    private Profile _profile;
    private ShopItem[] _shop = Array.Empty<ShopItem>();
    private CoinLine[] _history = Array.Empty<CoinLine>();
    private LeaderboardRow[] _top = Array.Empty<LeaderboardRow>();
    private bool _busy;
    private GUISkin _skin;

    private void Start()
    {
        _client = new OnlineClient(server);
        if (_client.IsLoggedIn) Run(Reload);
    }

    private async Task Reload()
    {
        _profile = await _client.GetProfileAsync(destroyCancellationToken);
        _shop = await _client.GetShopAsync(destroyCancellationToken);
        _history = await _client.GetCoinHistoryAsync(cancel: destroyCancellationToken);
        _top = await _client.GetLeaderboardAsync(destroyCancellationToken);
    }

    // One place that turns every failure into something the player can read.
    private async void Run(Func<Task> action)
    {
        _busy = true;
        _message = "...";
        try
        {
            await action();
            _message = "";
        }
        catch (OnlineException e)
        {
            _message = e.Message;
            if (e.Error == OnlineError.LoginNeeded) _profile = null;
        }
        catch (OperationCanceledException) { }
        finally { _busy = false; }
    }

    private void OnGUI()
    {
        if (_skin == null) _skin = MakeSkin();
        GUI.skin = _skin;
        float scale = Mathf.Max(1, Screen.height / 720f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        var screen = new Rect(0, 0, Screen.width / scale, Screen.height / scale);
        GUI.DrawTexture(screen, Fill("#191a1d"));

        float width = Mathf.Min(420, screen.width - 32);
        GUILayout.BeginArea(new Rect((screen.width - width) / 2, 32, width, screen.height - 64));
        GUI.enabled = !_busy;

        if (_profile == null) DrawLogin();
        else DrawPlayer();

        GUI.enabled = true;
        GUILayout.Label(_message);
        GUILayout.EndArea();
    }

    private void DrawLogin()
    {
        GUILayout.Label("Online Kit", "title");
        GUILayout.Label("Username");
        _username = GUILayout.TextField(_username, 20);
        GUILayout.Label("Password, at least 8 characters");
        _password = GUILayout.PasswordField(_password, '*', 100);
        GUILayout.Space(8);
        if (GUILayout.Button("Log in", "main")) Run(async () => { await _client.LoginAsync(_username, _password); await Reload(); });
        if (GUILayout.Button("New account")) Run(async () => { await _client.RegisterAsync(_username, _password); await Reload(); });
    }

    private void DrawPlayer()
    {
        GUILayout.Label(_profile.username);
        GUILayout.Label($"{_profile.coins} coins", "title");

        GUILayout.Label("Shop");
        foreach (var item in _shop)
            if (GUILayout.Button($"{item.name}, {item.price} coins"))
                Run(async () => { await _client.BuyAsync(item.id); await Reload(); });

        GUILayout.Label("Coin history");
        foreach (var line in _history) Row(line.reason, line.amount.ToString("+0;-0;0"));

        GUILayout.Label("Leaderboard");
        foreach (var row in _top) Row($"{row.rank}. {row.username}", row.score.ToString());

        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Refresh")) Run(Reload);
        if (GUILayout.Button("Log out"))
        {
            _client.Logout();
            _profile = null;
        }
        GUILayout.EndHorizontal();
    }

    private static void Row(string name, string value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(name, "row");
        GUILayout.FlexibleSpace();
        GUILayout.Label(value, "row");
        GUILayout.EndHorizontal();
    }

    private static GUISkin MakeSkin()
    {
        var skin = Instantiate(GUI.skin);
        skin.label = new GUIStyle { fontSize = 14, wordWrap = true, margin = new RectOffset(0, 0, 8, 2), normal = { textColor = Hex("#a9a8a4") } };
        var button = new GUIStyle { name = "button", fontSize = 16, alignment = TextAnchor.MiddleCenter, fixedHeight = 44, margin = new RectOffset(0, 0, 4, 4) };
        Paint(button, "#f1efea", "#2d2f33", "#3a3c41");
        var main = new GUIStyle(button) { name = "main", fontStyle = FontStyle.Bold };
        Paint(main, "#241a00", "#f0b429", "#ffc849");
        skin.button = button;
        skin.textField = new GUIStyle(skin.textField) { fontSize = 16, fixedHeight = 44, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 12, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
        Paint(skin.textField, "#f1efea", "#2d2f33", "#2d2f33");
        skin.customStyles = new[]
        {
            main,
            new GUIStyle(skin.label) { name = "title", fontSize = 32, normal = { textColor = Hex("#f0b429") } },
            new GUIStyle(skin.label) { name = "row", fontSize = 16, margin = new RectOffset(0, 0, 2, 2), normal = { textColor = Hex("#f1efea") } },
        };
        return skin;
    }

    private static void Paint(GUIStyle style, string text, string back, string lit)
    {
        style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = Hex(text);
        style.normal.background = style.active.background = Fill(back);
        style.hover.background = style.focused.background = Fill(lit);
    }

    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> Fills = new();

    private static Texture2D Fill(string hex)
    {
        if (Fills.TryGetValue(hex, out var made) && made != null) return made;
        var fill = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        fill.SetPixel(0, 0, Hex(hex));
        fill.Apply();
        return Fills[hex] = fill;
    }

    private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var color) ? color : Color.magenta;
}
