using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RuleBreakerTile : MonoBehaviour
{
    public int x, y;
    public int number;
    public int colorID;
    public int shapeID; // 0: Square, 1: Circle, 2: Triangle, 3: Diamond
    public bool isSelected;

    [Header("Visuals")]
    public Image backgroundImage;
    public Image shapeImage;
    public TextMeshProUGUI numberText;
    
    private RuleBreakerPuzzle puzzle;
    private Color originalColor;

    public void Setup(int x, int y, RuleBreakerPuzzle puzzle, int num, int colorIdx, int shapeIdx, Color color, Sprite shapeSprite)
    {
        this.x = x;
        this.y = y;
        this.puzzle = puzzle;
        this.number = num;
        this.colorID = colorIdx;
        this.shapeID = shapeIdx;
        this.originalColor = color;

        if (backgroundImage != null)
        {
            var face=PuzzleProductionArt.Sprite("rule_plate");
            if(face!=null) backgroundImage.sprite=face;
            backgroundImage.color = originalColor;
        }
        if (shapeImage != null)
        {
            RelayoutChild(shapeImage.rectTransform, new Vector2(.13f,.18f), new Vector2(.57f,.82f));
            shapeImage.sprite = shapeSprite;
            shapeImage.color = Color.white;
            shapeImage.preserveAspect = true;
            shapeImage.raycastTarget = false;
        }
        if (numberText != null)
        {
            RelayoutChild(numberText.rectTransform, new Vector2(.55f,.14f), new Vector2(.96f,.86f));
            numberText.text = number.ToString();
            numberText.color = Color.white;
            numberText.fontStyle = FontStyles.Bold;
            numberText.alignment = TextAlignmentOptions.Center;
            numberText.enableAutoSizing = true;
            numberText.fontSizeMin = 14;
            numberText.fontSizeMax = 44;
            numberText.raycastTarget = false;
        }
        
        SetSelected(false);
    }

    static void RelayoutChild(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        if (backgroundImage != null)
        {
            backgroundImage.color = selected ? Color.Lerp(originalColor,new Color32(255,223,145,255),.42f) :
                Color.Lerp(originalColor,Color.white,.24f);
            if(numberText!=null)numberText.color=selected?new Color32(255,228,157,255):Color.white;
            transform.localScale = Vector3.one * (selected ? 1.06f : 1f);
        }
    }

    public void OnClick()
    {
        puzzle.OnTileClicked(this);
    }
}
