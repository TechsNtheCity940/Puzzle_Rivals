using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Opt-in profile screen overlay. Account and practice/guest data never mix.</summary>
public sealed class RivalCloudProfilePanel : MonoBehaviour
{
    private static readonly string[] Slots = { "avatar", "background", "frame", "nameplate", "emblem", "banner" };
    private readonly List<Button> actions = new List<Button>();
    private RectTransform modal, signIn, profile;
    private TMP_InputField email, password, tag;
    private TMP_Text launcherLabel, message, summary, slotText, itemText;
    private Button equip, prev, next;
    private PlayerCard cloudCard;
    private TMP_Text artNote;
    [Serializable] private sealed class ArtIndex { public ArtItem[] items; }
    [Serializable] private sealed class ArtItem { public string id, slot; public int nativeId; }
    private ArtIndex artIndex;
    private Action back;
    private bool busy;
    private int slotIndex, itemIndex;
    private RivalCloudAccount.Item selected;
    private static readonly Color32 Ink = new Color32(5, 11, 31, 255);
    private static readonly Color32 Cyan = new Color32(97, 241, 255, 255);
    private static readonly Color32 Soft = new Color32(167, 185, 218, 255);

    public static void Attach(RectTransform canvas, Action goBack)
    {
        if (canvas == null || canvas.Find("Rival Account Sync") != null) return;
        var root = Box("Rival Account Sync", canvas, Color.clear, false);
        Fit(root, 0, 0, 1, 1);
        var panel = root.gameObject.AddComponent<RivalCloudProfilePanel>();
        panel.back = goBack;
        panel.Build(root);
        if (RivalCloudAccount.SignedIn) panel.Show();
        else panel.Render(true);
    }

    private void Build(RectTransform root)
    {
        var launcher = MakeButton("Cloud Profile", root, Show, false);
        var lr = (RectTransform)launcher.transform;
        Fit(lr,.5f,0,.5f,0);
        lr.offsetMin=new Vector2(-108,14); lr.offsetMax=new Vector2(108,63);
        launcherLabel = launcher.GetComponentInChildren<TMP_Text>();
        modal = Box("Account modal",root,new Color32(4, 7, 20, 245),true);
        Fit(modal,0,0,1,1);
        var card = Box("Account card",modal,new Color32(14,27,53,255),true);
        Fit(card,.08f,.06f,.92f,.94f);
        var edge=Box("Cyan accent",card,Cyan,false); Fit(edge,0,.98f,1,1);
        Place(Label("Title",card,"PUZZLE RIVALS  /  CLOUD PROFILE",37,Cyan),.045f,.87f,.96f,.975f);
        Place(Label("Privacy line",card,"Account progress and local guest practice are kept separate.",22,Soft),.045f,.793f,.955f,.87f);
        message = Label("Account status",card,"",23,Cyan);
        Place(message,.045f,.102f,.955f,.20f);
        At(MakeButton("Back",card,Close,false),.045f,.025f,.25f,.10f);

        signIn = Box("Sign in fields",card,Color.clear,false);
        Fit(signIn,.045f,.20f,.955f,.79f);
        Place(Label("Email label",signIn,"Account email",23,Soft),0,.83f,1,1);
        email = Field("Email",signIn,TMP_InputField.ContentType.EmailAddress,254,0,.61f,1,.83f);
        Place(Label("Password label",signIn,"Password",23,Soft),0,.44f,1,.61f);
        password = Field("Password",signIn,TMP_InputField.ContentType.Password,128,0,.21f,1,.44f);
        At(MakeButton("Sign in",signIn,SignIn),.57f,.01f,1,.17f);

        profile = Box("Synced profile",card,Color.clear,false);
        Fit(profile,.045f,.20f,.955f,.795f);
        summary = Label("Account summary",profile,"",27,Color.white);
        summary.alignment = TextAlignmentOptions.TopLeft;
        Place(summary,0,.625f,.57f,1);
        var cardPreview = new GameObject("Synchronized Rival ID", typeof(RectTransform), typeof(PlayerCard));
        cardPreview.transform.SetParent(profile,false);
        Fit((RectTransform)cardPreview.transform,.60f,.67f,1,.98f);
        cloudCard=cardPreview.GetComponent<PlayerCard>();
        artNote=Label("Account art note",profile,"",16,Soft);
        Place(artNote,.60f,.615f,1,.668f);
        var manifest=Resources.Load<TextAsset>("RivalCloudCosmetics");
        if(manifest!=null)artIndex=JsonUtility.FromJson<ArtIndex>(manifest.text);
        Place(Label("Tag label",profile,"PUZZLE TAG",20,Soft),0,.52f,1,.62f);
        tag = Field("Puzzle Tag",profile,TMP_InputField.ContentType.Standard,20,0,.37f,.64f,.52f);
        At(MakeButton("Save tag",profile,SaveTag),.66f,.37f,1,.52f);
        slotText = Label("Cosmetic slot",profile,"",21,Soft);
        Place(slotText,0,.245f,.36f,.36f);
        At(MakeButton("Next slot",profile,NextSlot),.37f,.245f,.68f,.36f);
        equip=MakeButton("Equip",profile,EquipItem);
        At(equip,.70f,.245f,1,.36f);
        itemText = Label("Cosmetic item",profile,"",22,Color.white);
        Place(itemText,.16f,.11f,.84f,.24f);
        prev=MakeButton("<",profile,()=>Advance(-1));
        next=MakeButton(">",profile,()=>Advance(1));
        At(prev,0,.11f,.14f,.24f);
        At(next,.86f,.11f,1,.24f);
        Place(Label("Store note",profile,"Account inventory is synced. Account checkout is not available in this test.",17,Soft),0,0,1,.105f);
        At(MakeButton("Refresh",card,Refresh),.42f,.025f,.66f,.10f);
        At(MakeButton("Sign out",card,SignOut),.70f,.025f,.955f,.10f);
        modal.gameObject.SetActive(false);
    }

    private void Show()
    {
        modal.gameObject.SetActive(true);
        modal.SetAsLastSibling();
        transform.parent.Find("RivalCommunitySupport")?.SetAsLastSibling();
        Render(true);
        if (RivalCloudAccount.SignedIn) Refresh();
        else message.text = "Sign in with your existing Puzzle Rivals account.";
    }

    private void Close()
    {
        if (busy) return;
        password.SetTextWithoutNotify("");
        if (RivalCloudAccount.SignedIn) back?.Invoke();
        else modal.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (password != null) password.SetTextWithoutNotify("");
    }

    private void Render(bool replaceTag)
    {
        bool active = RivalCloudAccount.SignedIn;
        launcherLabel.text = active ? "Account profile" : "Cloud Profile";
        profile.gameObject.SetActive(active);
        signIn.gameObject.SetActive(!active);
        foreach (var b in actions)
        {
            if (b.name == "Refresh" || b.name == "Sign out") b.gameObject.SetActive(active);
            b.interactable = !busy;
        }
        if (!active) return;
        var p = RivalCloudAccount.Current;
        if (replaceTag) { tag.SetTextWithoutNotify(p?.tag ?? ""); FocusEquipped(); }
        UpdateCard(p);
        if (p == null)
        {
            summary.text = "Set your Puzzle Tag to start your synced account profile.";
        }
        else
        {
            var level = p.level;
            string progress = level == null ? "LEVEL -" :
                level.number >= level.max && level.max == 99 ? "LEVEL 99  /  MAX" :
                $"LEVEL {level.number}   {level.xpIntoLevel}/{level.xpForNext} win XP";
            string stats = p.stats == null ? "No verified match stats yet" :
                $"WINS {p.stats.wins}  /  MATCHES {p.stats.matches}  /  RANK {p.stats.rp} RP";
            string wallet = p.wallet == null ? "Account balances unavailable" :
                $"COINS {p.wallet.coins}  /  GEMS {p.wallet.gems}";
            string extras = !string.IsNullOrEmpty(p.stats?.favoritePuzzle) ? $"\nFAVORITE  {p.stats.favoritePuzzle}" : "";
            if (!string.IsNullOrEmpty(p.nemesis?.tag)) extras += $"\nNEMESIS  {p.nemesis.tag} ({p.nemesis.losses} losses)";
            if (p.seasons?.Length > 0) extras += $"\nSEASON PASS  {Array.FindAll(p.seasons,x=>x!=null&&x.premium).Length} premium";
            summary.text = $"{progress}\n{stats}\n{wallet}{extras}";
        }
        ShowCosmetic();
    }

    private void NextSlot()
    {
        slotIndex=(slotIndex+1)%Slots.Length;
        FocusEquipped();
        ShowCosmetic();
    }

    private void FocusEquipped()
    {
        itemIndex=0;
        var p=RivalCloudAccount.Current;
        var slot=Slots[slotIndex];
        var id=p?.loadout?.ItemFor(slot);
        if (string.IsNullOrEmpty(id) || p.inventory==null) return;
        var filtered=Array.FindAll(p.inventory,x=>x!=null&&x.slot==slot&&!string.IsNullOrEmpty(x.id));
        int index=Array.FindIndex(filtered,x=>x.id==id);
        if(index>=0)itemIndex=index;
    }

    private Sprite Resolve(RivalCloudAccount.Profile p,string slot,CosmeticCategory category,ref bool missing)
    {
        string id=p.loadout?.ItemFor(slot);
        if(string.IsNullOrEmpty(id))return null;
        var pair=artIndex?.items!=null?Array.Find(artIndex.items,x=>x!=null&&x.id==id&&x.slot==slot):null;
        var lib=CosmeticLibrary.Instance;
        var sprite=pair!=null&&lib!=null?lib.SpriteById(category,pair.nativeId):null;
        if(sprite==null)missing=true;
        return sprite;
    }

    private void UpdateCard(RivalCloudAccount.Profile p)
    {
        if(cloudCard==null)return;
        cloudCard.gameObject.SetActive(p!=null);
        if(p==null){artNote.text="";return;}
        bool missing=false;
        cloudCard.ApplyLoadout(new CosmeticLoadout {
            avatar=Resolve(p,"avatar",CosmeticCategory.Avatar,ref missing),
            background=Resolve(p,"background",CosmeticCategory.BackgroundCard,ref missing),
            frame=Resolve(p,"frame",CosmeticCategory.Frame,ref missing),
            nameplate=Resolve(p,"nameplate",CosmeticCategory.Nameplate,ref missing),
            emblem=Resolve(p,"emblem",CosmeticCategory.Emblem,ref missing),
            banner=Resolve(p,"banner",CosmeticCategory.Banner,ref missing)
        });
        cloudCard.nameText.text=p.tag;
        cloudCard.rankText.text=p.level!=null?$"LEVEL {p.level.number}":"";
        cloudCard.solvedText.text="";
        artNote.text=missing?"Some equipped artwork is not installed.":"Synced Rival ID";
    }

    private void Advance(int direction) { itemIndex += direction; ShowCosmetic(); }

    private void ShowCosmetic()
    {
        var p = RivalCloudAccount.Current;
        var slot = Slots[slotIndex];
        var choices = p?.inventory == null ? Array.Empty<RivalCloudAccount.Item>() :
            Array.FindAll(p.inventory, item => item != null && !string.IsNullOrEmpty(item.id) && item.slot == slot);
        slotText.text = slot.ToUpperInvariant();
        if (choices.Length == 0)
        {
            itemIndex=0;
            selected=null;
            itemText.text="No owned items in this slot";
        }
        else
        {
            itemIndex=(itemIndex%choices.Length+choices.Length)%choices.Length;
            selected=choices[itemIndex];
            bool worn=p.loadout?.ItemFor(slot)==selected.id;
            itemText.text=$"{selected.label ?? selected.id}  ({itemIndex+1}/{choices.Length})" + (worn?"  EQUIPPED":"");
        }
        prev.interactable=next.interactable=!busy && choices.Length>1;
        equip.interactable=!busy && selected!=null && p.loadout?.ItemFor(slot)!=selected.id;
    }

    private void SignIn()
    {
        var address=(email.text ?? "").Trim();
        var pass=password.text;
        if (address.Length==0 || string.IsNullOrEmpty(pass))
        { message.text="Enter your account email and password."; return; }
        password.SetTextWithoutNotify("");
        Begin(done=>RivalCloudAccount.SignIn(address,pass,done),"Signed in. Account profile synced.",true);
    }
    private void Refresh() => Begin(RivalCloudAccount.Refresh,"Account profile synced.",true);
    private void SaveTag()
    {
        var value=(tag.text ?? "").Trim();
        Begin(done=>RivalCloudAccount.SaveTag(value,done),"Puzzle Tag saved.",true);
    }
    private void EquipItem()
    {
        var item=selected;
        Begin(done=>RivalCloudAccount.Equip(item,done),"Item equipped on your account.",false);
    }
    private void SignOut() => Begin(RivalCloudAccount.SignOut,"Signed out. Your guest save is unchanged.",true);

    private void Begin(Func<Action<string>, IEnumerator> start, string success, bool replaceTag)
    {
        if (busy) return;
        busy=true;
        message.text="Working...";
        Render(false);
        StartCoroutine(start(error=>{
            busy=false;
            message.text=error ?? success;
            Render(error==null && replaceTag);
        }));
    }

    private static TMP_InputField Field(string title, RectTransform parent,TMP_InputField.ContentType mode,
        int limit,float left,float bottom,float right,float top)
    {
        var box=Box(title,parent,Ink,true); Fit(box,left,bottom,right,top);
        var view=Box("Viewport",box,Color.clear,false); Fit(view,0,0,1,1);
        view.offsetMin=new Vector2(11,4); view.offsetMax=new Vector2(-11,-4);
        view.gameObject.AddComponent<RectMask2D>();
        var txt=Label("Input text",view,"",25,Color.white); Fit(txt.rectTransform,0,0,1,1);
        txt.enableAutoSizing=false;
        var input=box.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic=box.GetComponent<Image>(); input.textViewport=view; input.textComponent=txt;
        input.richText=false; input.lineType=TMP_InputField.LineType.SingleLine; input.characterLimit=limit; input.contentType=mode;
        return input;
    }
    private Button MakeButton(string title,RectTransform parent,Action callback,bool track=true)
    {
        var r=Box(title,parent,new Color32(31,64,97,255),true);
        var button=r.gameObject.AddComponent<Button>(); button.targetGraphic=r.GetComponent<Image>();
        var colors=button.colors;
        colors.highlightedColor=new Color32(159,230,255,255); button.colors=colors;
        var label=Label("Label",r,title,23,Color.white); label.alignment=TextAlignmentOptions.Center;
        Fit(label.rectTransform,0,0,1,1);
        button.onClick.AddListener(()=>callback());
        if(track)actions.Add(button);
        return button;
    }
    private static RectTransform Box(string title,RectTransform parent,Color color,bool raycast)
    {
        var r=new GameObject(title,typeof(RectTransform),typeof(Image)).GetComponent<RectTransform>();
        r.SetParent(parent,false);
        var image=r.GetComponent<Image>(); image.color=color; image.raycastTarget=raycast;
        return r;
    }
    private static TMP_Text Label(string title,RectTransform parent,string content,int size,Color color)
    {
        var text=new GameObject(title,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent,false);
        text.text=content; text.color=color; text.fontSize=size; text.fontSizeMin=12; text.fontSizeMax=size;
        text.enableAutoSizing=true; text.raycastTarget=false; text.richText=false;
        text.alignment=TextAlignmentOptions.Left; text.overflowMode=TextOverflowModes.Ellipsis;
        return text;
    }
    private static void Place(TMP_Text text,float x0,float y0,float x1,float y1)=>Fit(text.rectTransform,x0,y0,x1,y1);
    private static void At(Button button,float x0,float y0,float x1,float y1)=>Fit((RectTransform)button.transform,x0,y0,x1,y1);
    private static void Fit(RectTransform r,float x0,float y0,float x1,float y1)
    { r.anchorMin=new Vector2(x0,y0); r.anchorMax=new Vector2(x1,y1); r.offsetMin=Vector2.zero; r.offsetMax=Vector2.zero; }
}
