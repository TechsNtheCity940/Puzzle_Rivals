using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>Authoritative account data. Nothing here is copied to or read from guest saves.</summary>
public static class RivalCloudAccount
{
    [Serializable] public sealed class Profile
    {
        public string id, tag;
        public Stats stats;
        public Level level;
        public Wallet wallet;
        public Item[] inventory;
        public Loadout loadout;
        public Season[] seasons;
        public Nemesis nemesis;
    }
    [Serializable] public sealed class Stats { public int matches, wins, rp, bestScore; public string favoritePuzzle, bestScoreMode; }
    [Serializable] public sealed class Level { public int number, xpIntoLevel, xpForNext, max; public long xp; }
    [Serializable] public sealed class Wallet { public long coins, gems; }
    [Serializable] public sealed class Item { public string id, slot, label, asset; }
    [Serializable] public sealed class Season { public string id, name; public int xp; public bool premium; }
    [Serializable] public sealed class Nemesis { public string tag; public int losses, meetings; }
    [Serializable] public sealed class Loadout
    {
        public string avatar, background, frame, nameplate, emblem, banner;
        public string ItemFor(string slot)
        {
            switch (slot)
            {
                case "avatar": return avatar;
                case "background": return background;
                case "frame": return frame;
                case "nameplate": return nameplate;
                case "emblem": return emblem;
                case "banner": return banner;
                default: return null;
            }
        }
    }
    [Serializable] private sealed class Settings { public string url, publishableKey; }
    [Serializable] private sealed class Credential { public string email, password; }
    [Serializable] private sealed class Auth { public string access_token; }
    [Serializable] private sealed class Tag { public string tag; }
    [Serializable] private sealed class EquipData { public string slot, item_id; }

    public struct Reply
    {
        public readonly long status;
        public readonly string body;
        public bool Success => status >= 200 && status < 300;
        public Reply(long status, string body) { this.status = status; this.body = body; }
    }
    public interface ITransport
    {
        IEnumerator Post(string path, string json, string session, Action<Reply> callback);
    }

    private sealed class Supabase : ITransport
    {
        private readonly Settings settings;
        public Supabase()
        {
            var resource = Resources.Load<TextAsset>("RivalPublicCommunity");
            settings = resource == null ? null : Parse<Settings>(resource.text);
        }
        public IEnumerator Post(string path, string json, string session, Action<Reply> callback)
        {
            if (settings == null || settings.url?.Trim().TrimEnd('/') != "https://jikgzrzrubqezcfrzpdj.supabase.co"
                || string.IsNullOrWhiteSpace(settings.publishableKey) ||
                !settings.publishableKey.StartsWith("sb_publishable_", StringComparison.Ordinal))
            { callback(new Reply(0, null)); yield break; }

            byte[] payload = Encoding.UTF8.GetBytes(json ?? "{}");
            using (var request = new UnityWebRequest(settings.url.Trim().TrimEnd('/') + path, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 12;
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("apikey", settings.publishableKey);
                if (!string.IsNullOrEmpty(session)) request.SetRequestHeader("Authorization", "Bearer " + session);
                try
                {
                    yield return request.SendWebRequest();
                    var data = request.downloadedBytes < 262144 ? request.downloadHandler.text : null;
                    callback(new Reply(request.responseCode, data));
                }
                finally { Array.Clear(payload, 0, payload.Length); }
            }
        }
    }

    private static ITransport hosted;
    private static string token;
    private static int generation;
    private static ITransport Transport => hosted ?? (hosted = new Supabase());
    private const string Rpc = "/rest/v1/rpc/";
    public static bool SignedIn => !string.IsNullOrEmpty(token);
    public static Profile Current { get; private set; }
    public const string StoreUnavailable = "Account checkout is not enabled yet. Your guest balance was not used.";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearAtStartup() { token = null; Current = null; hosted = null; ++generation; }

    private static T Parse<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json) || json.Trim() == "null") return null;
        try { return JsonUtility.FromJson<T>(json); }
        catch (ArgumentException) { return null; }
    }

    public static IEnumerator SignIn(string email, string password, Action<string> complete)
    {
        if (SignedIn) { complete("You are already signed in."); yield break; }
        int revision = ++generation;
        var result = new Reply();
        var json = JsonUtility.ToJson(new Credential { email = email, password = password });
        password = null;
        yield return Transport.Post("/auth/v1/token?grant_type=password", json, null, x => result = x);
        json = null;
        if (revision != generation) yield break;
        var session = result.Success ? Parse<Auth>(result.body)?.access_token : null;
        if (string.IsNullOrEmpty(session))
        {
            complete(result.status == 0 ? "Could not reach account sign-in." : result.status == 429 ?
                "Too many sign-in attempts. Try again later." : "Could not sign in with those details.");
            yield break;
        }
        result = new Reply();
        yield return Transport.Post(Rpc + "rival_preview_profile", "{}", session, x => result = x);
        if (revision != generation) yield break;
        if (!result.Success)
        {
            complete(result.status == 403 ? "This account is not enabled for the private preview." : "Could not load your account.");
            yield break;
        }
        if (!TryProfile(result, true, out var profile))
        { complete("The account response could not be read."); yield break; }
        token = session;
        Current = profile;
        complete(null);
    }

    public static IEnumerator Refresh(Action<string> callback) => Sync("rival_preview_profile", "{}", true, callback);

    public static bool ValidTag(string tag)
    {
        if (tag == null || tag.Length < 3 || tag.Length > 20) return false;
        foreach (var c in tag)
            if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                return false;
        return true;
    }

    public static IEnumerator SaveTag(string tag, Action<string> callback)
    {
        if (!ValidTag(tag)) { callback("Use 3-20 letters, numbers, or underscores."); yield break; }
        yield return Sync("rival_preview_set_tag", JsonUtility.ToJson(new Tag { tag = tag }), false, callback);
    }

    public static IEnumerator Equip(Item item, Action<string> callback)
    {
        if (item == null || Current?.inventory == null ||
            !Array.Exists(Current.inventory, x => x != null && x.id == item.id && x.slot == item.slot))
        { callback("This item is not in your account inventory."); yield break; }
        yield return Sync("rival_preview_equip", JsonUtility.ToJson(new EquipData { slot = item.slot, item_id = item.id }),
            false, callback);
    }

    private static bool TryProfile(Reply result, bool allowNew, out Profile profile)
    {
        profile = Parse<Profile>(result.body);
        return (profile != null && !string.IsNullOrEmpty(profile.id) && ValidTag(profile.tag)) ||
               (allowNew && result.body?.Trim() == "null");
    }

    private static IEnumerator Sync(string function, string json, bool allowNew, Action<string> complete)
    {
        if (!SignedIn) { complete("Sign in before syncing your profile."); yield break; }
        int revision = generation;
        var result = new Reply();
        yield return Transport.Post(Rpc + function, json, token, x => result = x);
        if (revision != generation) yield break;
        if (result.Success && TryProfile(result, allowNew, out var profile))
        { Current = profile; complete(null); yield break; }
        if (result.status == 401)
        {
            ClearLocalSession(); complete("Your sign-in expired. Sign in again."); yield break;
        }
        complete(result.status == 409 ? "That Puzzle Tag is already taken." : result.status == 403 ?
            "The account does not have permission for this change." :
            "Could not sync. No guest data was changed.");
    }

    private static void ClearLocalSession() { token = null; Current = null; ++generation; }
    public static IEnumerator SignOut(Action<string> callback)
    {
        var previous = token;
        ClearLocalSession();
        callback(null);
        if (!string.IsNullOrEmpty(previous))
            yield return Transport.Post("/auth/v1/logout?scope=local", "{}", previous, _ => {});
    }
}
