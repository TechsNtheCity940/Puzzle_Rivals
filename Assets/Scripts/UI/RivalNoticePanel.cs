using System;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public enum RivalNoticeSurface { MainMenu, Profile, LobbyLoading, LiveMatch }

// Owned by the eligible screen, never by a persistent gameplay HUD.
public sealed class RivalNoticePanel : MonoBehaviour
{
    public interface ITransport
    {
        IEnumerator Read(Action<bool, string> done);
        IEnumerator Submit(string message, string surface, string ticket, string request, Action<bool> done);
    }

    [Serializable] private sealed class Settings { public string url, publishableKey, communityGateway; }
    [Serializable] private sealed class Notice { public string message, updatedAt; }
    [Serializable] private sealed class Report { public string message, source, client_ticket, request_id; }
    [Serializable] private sealed class Receipt { public bool ok; public string id; }
    private sealed class Hosted : ITransport
    {
        private readonly string endpoint, key, gateway;
        public Hosted(Settings setup)
        {
            endpoint = setup != null ? setup.url?.Trim().TrimEnd('/') : null;
            key = setup != null ? setup.publishableKey?.Trim() : null;
            gateway = setup != null ? setup.communityGateway?.Trim() : null;
        }
        private IEnumerator Run(string rpc, string json, Action<string> done)
        {
            bool publicRelay = gateway == "https://jikgzrzrubqezcfrzpdj.supabase.co/functions/v1/game-community";
            if (!publicRelay && (endpoint != "https://jikgzrzrubqezcfrzpdj.supabase.co" || string.IsNullOrWhiteSpace(key)
                || !key.StartsWith("sb_publishable_", StringComparison.Ordinal)))
            { done(null); yield break; }
            if (publicRelay)
            {
                if (rpc == "rival_public_broadcast") json = "{\"action\":\"announcement\"}";
                else if (rpc == "rival_public_submit_problem" && json.StartsWith("{", StringComparison.Ordinal))
                    json = "{\"action\":\"report\"," + json.Substring(1);
                else { done(null); yield break; }
            }
            using (var request = new UnityWebRequest(publicRelay ? gateway : endpoint + "/rest/v1/rpc/" + rpc, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 12;
                request.SetRequestHeader("Content-Type", "application/json");
                if (!publicRelay) request.SetRequestHeader("apikey", key);
                yield return request.SendWebRequest();
                done(request.result == UnityWebRequest.Result.Success && request.downloadedBytes < 16384
                    ? request.downloadHandler.text : null);
            }
        }
        public IEnumerator Read(Action<bool, string> done)
        {
            return Run("rival_public_broadcast", "{}", json =>
            {
                var value = Parse<Notice>(json);
                done(value != null, value?.message);
            });
        }
        public IEnumerator Submit(string message, string surface, string ticket, string request, Action<bool> done)
        {
            return Run("rival_public_submit_problem", JsonUtility.ToJson(new Report {
                message = message, source = surface, client_ticket = ticket, request_id = request
            }), json =>
            {
                var receipt = Parse<Receipt>(json);
                done(receipt != null && receipt.ok && Guid.TryParse(receipt.id, out _));
            });
        }
        private static T Parse<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<T>(json); } catch (ArgumentException) { return null; }
        }
    }

    private const string TicketKey = "pr_report_ticket_v1";
    private static string recentNotice;
    private static string reportDraft; // Session memory only; never persist report text to disk.
    private static float noticeLoadedAt = -500, noticeAttemptAt = -500;
    private static ITransport hosted;
    private RivalNoticeSurface surface;
    private ITransport transport;
    private RectTransform root, banner, modal, openButton;
    private TMP_Text bannerLabel, feedback;
    private TMP_InputField reportInput;
    private Button sendButton;
    private CanvasGroup menuGate;
    private Coroutine ticker;
    private bool sending;
    private string requestId, attemptedText;

    public static bool ShowsAnnouncement(RivalNoticeSurface value) =>
        value == RivalNoticeSurface.MainMenu || value == RivalNoticeSurface.LobbyLoading;
    public static bool AllowsReports(RivalNoticeSurface value) =>
        value == RivalNoticeSurface.MainMenu || value == RivalNoticeSurface.Profile || value == RivalNoticeSurface.LobbyLoading;

    public static RivalNoticePanel Attach(RectTransform parent, RivalNoticeSurface value, ITransport customTransport = null, CanvasGroup gate = null)
    {
        if (parent == null || !AllowsReports(value)) return null;
        var existing = parent.Find("RivalCommunitySupport");
        if (existing != null) return existing.GetComponent<RivalNoticePanel>();
        var go = new GameObject("RivalCommunitySupport", typeof(RectTransform));
        go.SetActive(false);
        var body = (RectTransform)go.transform;
        body.SetParent(parent, false);
        Fit(body, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var panel = go.AddComponent<RivalNoticePanel>();
        panel.surface = value;
        panel.menuGate = gate;
        panel.root = body;
        panel.transport = customTransport ?? (hosted ??= MakeHosted());
        panel.Build();
        go.SetActive(true);
        return panel;
    }

    private static ITransport MakeHosted()
    {
        var file = Resources.Load<TextAsset>("RivalPublicCommunity");
        Settings setup = null;
        if (file != null) { try { setup = JsonUtility.FromJson<Settings>(file.text); } catch (ArgumentException) { } }
        return new Hosted(setup);
    }

    private void OnEnable() { if (root != null && ShowsAnnouncement(surface)) ticker = StartCoroutine(NoticeLoop()); }
    private void OnDisable()
    {
        if (ticker != null) StopCoroutine(ticker);
        ticker = null;
        StopAllCoroutines();
        sending = false;
        if (modal != null) modal.gameObject.SetActive(false);
        if (sendButton != null) sendButton.interactable = true;
    }

    private IEnumerator NoticeLoop()
    {
        while (true)
        {
            // The Main menu root exists during the splash screen but starts noninteractive.
            var visible = menuGate == null || menuGate.alpha > .98f;
            if (visible) PaintNotice();
            // Prefetch during the splash so a short lobby needn't wait for a fresh fetch.
            if (transport != null && Time.realtimeSinceStartup - noticeAttemptAt >= 25)
            {
                yield return transport.Read((ok, text) =>
                {
                    noticeAttemptAt = Time.realtimeSinceStartup;
                    if (!ok) return;
                    recentNotice = ScrubNotice(text);
                    noticeLoadedAt = Time.realtimeSinceStartup;
                    PaintNotice();
                });
            }
            yield return new WaitForSecondsRealtime(.5f);
        }
    }

    public static string ScrubNotice(string value)
    {
        var text = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length > 240 ? text.Substring(0, char.IsHighSurrogate(text[239]) ? 239 : 240) : text;
    }

    private void PaintNotice()
    {
        if (banner == null) return;
        var visible = Time.realtimeSinceStartup - noticeLoadedAt < 100 && !string.IsNullOrEmpty(recentNotice);
        banner.gameObject.SetActive(visible);
        if (visible) bannerLabel.text = recentNotice;
    }

    private void Build()
    {
        if (ShowsAnnouncement(surface))
        {
            banner = Box("Announcement", root, new Color32(10, 27, 51, 249), false);
            Fit(banner, new Vector2(.12f, 1f), new Vector2(.88f, 1f), new Vector2(0,-65), new Vector2(0,-10));
            var line = Box("Accent", banner, new Color32(78, 245, 255, 255), false);
            Fit(line, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(4, 0));
            bannerLabel = Text("Announcement text", banner, "", 26, TextAlignmentOptions.Center);
            Fit(bannerLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(15, 5), new Vector2(-15, -5));
            banner.gameObject.SetActive(false);
        }
        openButton = Btn("Report a Problem", root, () => {
            modal.gameObject.SetActive(true);
            modal.SetAsLastSibling();
            reportInput.SetTextWithoutNotify(reportDraft ?? "");
            reportInput.ActivateInputField();
            if (!sending) feedback.text = "";
        }).GetComponent<RectTransform>();
        Fit(openButton, new Vector2(1,0), new Vector2(1,0), new Vector2(-228,14), new Vector2(-15,63));

        modal = Box("Report dialog", root, new Color32(4, 5, 18, 226), true);
        Fit(modal, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var card = Box("Report card", modal, new Color32(18, 28, 61, 255), true);
        Fit(card,new Vector2(.12f,.23f),new Vector2(.88f,.77f),Vector2.zero,Vector2.zero);
        var title = Text("Report title",card,"REPORT A PROBLEM",42,TextAlignmentOptions.Left);
        Fit(title.rectTransform,new Vector2(.06f,.78f),new Vector2(.94f,.95f),Vector2.zero,Vector2.zero);

        var r = Box("Report body", card, new Color32(5,13,31,255), true);
        Fit(r,new Vector2(.06f,.30f),new Vector2(.94f,.77f),Vector2.zero,Vector2.zero);
        reportInput = r.gameObject.AddComponent<TMP_InputField>();
        reportInput.targetGraphic = r.GetComponent<Image>();
        reportInput.characterLimit = 2000;
        reportInput.onValueChanged.AddListener(value => reportDraft = value);
        reportInput.lineType = TMP_InputField.LineType.MultiLineNewline;
        reportInput.richText = false;
        var clip = Box("Text viewport",r,Color.clear,false);
        Fit(clip,Vector2.zero,Vector2.one,new Vector2(13,10),new Vector2(-13,-10));
        clip.gameObject.AddComponent<RectMask2D>();
        reportInput.textViewport = clip;
        var inputText = Text("Your report",clip,"",27,TextAlignmentOptions.TopLeft);
        Fit(inputText.rectTransform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
        inputText.enableAutoSizing = false;
        inputText.overflowMode = TextOverflowModes.Overflow;
        reportInput.textComponent = inputText;
        var hint = Text("Prompt",clip,"What happened? Please don’t include passwords or payment details.",23,TextAlignmentOptions.TopLeft);
        Fit(hint.rectTransform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
        hint.color = new Color32(155, 172, 212, 255);
        reportInput.placeholder = hint;
        feedback = Text("Report status",card,"",21,TextAlignmentOptions.Left);
        Fit(feedback.rectTransform,new Vector2(.06f,.18f),new Vector2(.94f,.29f),Vector2.zero,Vector2.zero);
        var cancel = Btn("Close",card,()=>{ if (!sending) modal.gameObject.SetActive(false); });
        Fit(cancel.GetComponent<RectTransform>(),new Vector2(.06f,.04f),new Vector2(.36f,.17f),Vector2.zero,Vector2.zero);
        sendButton = Btn("Send report",card,Send);
        Fit(sendButton.GetComponent<RectTransform>(),new Vector2(.63f,.04f),new Vector2(.94f,.17f),Vector2.zero,Vector2.zero);
        modal.gameObject.SetActive(false);
    }

    private void Send()
    {
        if (sending) return;
        var text = (reportInput.text ?? "").Trim();
        if (text.Length < 10) { feedback.text = "Please add at least 10 characters."; return; }
        if (text != attemptedText || requestId == null)
        {
            attemptedText = text; requestId = Guid.NewGuid().ToString();
        }
        StartCoroutine(SendReport(text));
    }

    private IEnumerator SendReport(string text)
    {
        sending = true; sendButton.interactable = false;
        feedback.text = "Sending…";
        var accepted = false;
        yield return transport.Submit(text, surface == RivalNoticeSurface.MainMenu ? "menu" :
            surface == RivalNoticeSurface.Profile ? "profile" : "lobby", GetTicket(), requestId, ok => accepted = ok);
        sending = false; sendButton.interactable = true;
        if (!accepted) { feedback.text = "Couldn’t send your report. Please retry in a moment."; yield break; }
        reportInput.text = ""; requestId = attemptedText = null;
        feedback.text = "Report sent. Thank you.";
    }

    private static string GetTicket()
    {
        var ticket = PlayerPrefs.GetString(TicketKey, "");
        if (Guid.TryParse(ticket, out _)) return ticket;
        ticket = Guid.NewGuid().ToString();
        PlayerPrefs.SetString(TicketKey,ticket); PlayerPrefs.Save();
        return ticket;
    }

    private static RectTransform Box(string name, RectTransform parent, Color color, bool raycast)
    {
        var box = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<RectTransform>();
        box.SetParent(parent,false);
        var image = box.GetComponent<Image>();
        image.color = color; image.raycastTarget = raycast;
        return box;
    }
    private static TextMeshProUGUI Text(string name,RectTransform parent,string text,int size,TextAlignmentOptions alignment)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent,false);
        label.text=text; label.color=new Color32(226,247,255,255); label.alignment=alignment;
        label.fontSize=size; label.fontSizeMin=13; label.fontSizeMax=size; label.enableAutoSizing=true;
        label.overflowMode=TextOverflowModes.Truncate; label.richText=false; label.raycastTarget=false;
        return label;
    }
    private static Button Btn(string name,RectTransform parent,Action invoke)
    {
        var r=Box(name,parent,new Color32(24,54,85,255),true);
        var b=r.gameObject.AddComponent<Button>(); b.targetGraphic=r.GetComponent<Image>();
        var colors=b.colors; colors.highlightedColor=new Color32(110,225,252,255); b.colors=colors;
        var text=Text("Label",r,name,24,TextAlignmentOptions.Center);
        Fit(text.rectTransform,Vector2.zero,Vector2.one,new Vector2(8,3),new Vector2(-8,-3));
        b.onClick.AddListener(()=>invoke()); return b;
    }
    private static void Fit(RectTransform x,Vector2 min,Vector2 max,Vector2 insetMin,Vector2 insetMax)
    { x.anchorMin=min; x.anchorMax=max; x.offsetMin=insetMin; x.offsetMax=insetMax; }
}
