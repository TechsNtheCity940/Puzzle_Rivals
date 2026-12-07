using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HexTile : MonoBehaviour
{
    public HexType Type;
    public int q, r;
    public int Rotation;
    public event System.Action<HexTile> OnClicked;

    private Image image;
    private Sprite[] batteryFrames;
    private Sprite conduitIdle, conduitLive;
    private Sprite batterySpriteFallback;
    private UISpriteSheetAnimator batteryAnimator;
    private RectTransform badge;
    private Image badgePlate;
    private TMP_Text badgeText;
    private Vector2 badgePosition;
    private Image[] batteryPorts;
    private int batteryState;

    private void Awake()
    {
        image = GetComponent<Image>();
        Button button = GetComponent<Button>();
        if (button != null) button.onClick.AddListener(OnClick);
    }

    public void Init(HexType type, Sprite sprite, Sprite[] animationFrames = null)
    {
        Type = type;
        if (image == null) image = GetComponent<Image>();
        if(image!=null)
        {
            if(Type==HexType.Battery)
            {
                var socket=PuzzleProductionArt.Sprite("hex_battery_socket");
                if(socket!=null)
                {
                    image.sprite=socket;
                    image.color=Color.white;
                    var indicator=new GameObject("Battery charge art",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                    var rt=indicator.rectTransform;
                    rt.SetParent(transform,false);
                    rt.anchorMin=new Vector2(.19f,.19f);
                    rt.anchorMax=new Vector2(.81f,.81f);
                    rt.offsetMin=rt.offsetMax=Vector2.zero;
                    indicator.raycastTarget=false;
                    image=indicator;
                }
            }
            else
            {
                var id=Type==HexType.Source?"hex_source":Type==HexType.Curve?"hex_curve":"hex_straight";
                conduitIdle=PuzzleProductionArt.Sprite(id);
                conduitLive=Type==HexType.Source?conduitIdle:PuzzleProductionArt.Sprite(id+"_live");
            }
            image.sprite=conduitIdle??sprite;
        }
        batteryFrames = animationFrames;
        batterySpriteFallback = sprite;
        SetPowered(false);
    }

    public void SetBadge(string value, float hexSize)
    {
        badgePosition = new Vector2(0, -hexSize * .59f);
        badgePlate = new GameObject("Charge badge", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        badge = badgePlate.rectTransform;
        badge.SetParent(transform, false);
        badge.anchorMin = badge.anchorMax = new Vector2(.5f, .5f);
        badge.sizeDelta = new Vector2(hexSize * (Type == HexType.Source ? .95f : .74f), hexSize * .43f);
        badgePlate.raycastTarget = false;
        var ink = new GameObject("Charge value", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        var rect = ink.rectTransform;
        rect.SetParent(badge, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        ink.text = value;
        ink.fontSize = hexSize * (Type == HexType.Source ? .30f : .39f);
        ink.fontStyle = FontStyles.Bold;
        ink.alignment = TextAlignmentOptions.Center;
        ink.raycastTarget = false;
        badgeText = ink;
        PaintBadge(false);
        if (Type == HexType.Battery)
        {
            batteryPorts = new Image[6];
            for (int face = 0; face < 6; face++)
            {
                var port = new GameObject("Battery inlet " + face, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                var r = port.rectTransform;
                var turn = Quaternion.Euler(0, 0, 60f * face);
                r.SetParent(transform, false);
                r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
                r.anchoredPosition = turn * new Vector3(hexSize * .76f, 0, 0);
                r.localRotation = turn;
                r.sizeDelta = new Vector2(hexSize * .13f, hexSize * .12f);
                port.color = new Color32(255, 203, 92, 245);
                port.raycastTarget = false;
                batteryPorts[face] = port;
            }
            badge.SetAsLastSibling();
        }
        PositionBadge();
    }

    public void Rotate() => SetRotation(Rotation + 60);

    public void SetRotation(int degrees)
    {
        Rotation = degrees % 360;
        if (Rotation < 0) Rotation += 360;
        Rotation = (Mathf.RoundToInt(Rotation / 60f) % 6) * 60;
        transform.localRotation = Quaternion.Euler(0f, 0f, Rotation);
        PositionBadge();
    }

    private void PositionBadge()
    {
        if (badge == null) return;
        Quaternion unrotate = Quaternion.Euler(0, 0, -Rotation);
        badge.localRotation = unrotate;
        badge.anchoredPosition = unrotate * (Vector3)badgePosition;
    }

    private void PaintBadge(bool powered)
    {
        if (badgePlate == null || badgeText == null) return;
        Color32 accent = Type == HexType.Battery ? BatteryAccent() : Type == HexType.Source ?
            new Color32(255, 212, 115, 255) : powered ? new Color32(185, 255, 253, 255) : new Color32(225, 239, 255, 255);
        badgePlate.color = Type == HexType.Battery ? new Color32(40, 28, 17, 252) :
            powered && Type != HexType.Source ? new Color32(3, 53, 67, 252) : new Color32(11, 23, 40, 252);
        badgeText.color = accent;
    }

    private Color32 BatteryAccent() =>
        batteryState == 2 ? new Color32(120, 255, 164, 255) :
        batteryState == 1 ? new Color32(255, 126, 167, 255) :
        batteryState == -1 ? new Color32(255, 172, 112, 255) : new Color32(255, 219, 130, 255);

    public void SetBatteryState(int state)
    {
        batteryState = state;
        SetPowered(state == 2);
        if (state == -1 || state == 1) image.color = BatteryAccent();
        if (batteryPorts != null)
            foreach (var port in batteryPorts) port.color = BatteryAccent();
        PaintBadge(state == 2);
    }

    public void SetPowered(bool powered)
    {
        if (image == null) image = GetComponent<Image>();
        if(image!=null && conduitIdle!=null)
        {
            image.sprite=powered?conduitLive??conduitIdle:conduitIdle;
            image.color=Color.white;
        }
        else if (image != null)
            image.color = Type == HexType.Source ? new Color32(255,201,83,255) : powered ? (Type == HexType.Battery ? new Color(0.45f,1f,0.65f) : Color.cyan) : Color.white;

        PaintBadge(powered);

        if (Type == HexType.Battery && image != null)
        {
            if (batteryAnimator == null) batteryAnimator = image.GetComponent<UISpriteSheetAnimator>();
            if (powered && batteryFrames != null && batteryFrames.Length > 0)
            {
                if (batteryAnimator == null) batteryAnimator = image.gameObject.AddComponent<UISpriteSheetAnimator>();
                if (batteryAnimator.frames != batteryFrames) batteryAnimator.PlaySet(batteryFrames, 12f, false, () => {
                    if (image != null && batterySpriteFallback != null) image.sprite = batterySpriteFallback;
                });
            }
            else if (batteryAnimator != null)
            {
                batteryAnimator.Stop();
                if (batterySpriteFallback != null) image.sprite = batterySpriteFallback;
            }
        }
    }

    public void OnClick() => OnClicked?.Invoke(this);
}

