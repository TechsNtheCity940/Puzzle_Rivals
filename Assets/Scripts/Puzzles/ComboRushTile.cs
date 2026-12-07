using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class ComboRushTile : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler
{
    public int x, y;
    public int colorID;
    public bool isSelected;

    private ComboRushPuzzle puzzle;
    private Image image;
    private Color originalColor;
    private bool showSprite;
    private Sprite idleGem, selectedGem;
    private bool swiped;

    public void Setup(int x, int y, ComboRushPuzzle puzzle, int colorID, Color color)
    {
        this.x = x;
        this.y = y;
        this.puzzle = puzzle;
        this.colorID = colorID;
        originalColor = color;
        image = GetComponent<Image>();
        var library = PuzzleAssetLibrary.Instance;
        var art = library != null ? library.comboTiles : null;
        showSprite = art != null && colorID >= 0 && colorID < art.Length && art[colorID] != null;
        idleGem = PuzzleProductionArt.Gem(colorID);
        selectedGem = idleGem != null ? PuzzleProductionArt.Sprite("gem_"+colorID+"_selected") : null;
        if (idleGem != null) { image.sprite = idleGem; showSprite = true; }
        else if (showSprite) image.sprite = art[colorID];
        image.raycastTarget = true;
        image.preserveAspect = true;
        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        if (image == null) return;
        if(idleGem!=null)image.sprite=selected?(selectedGem??idleGem):idleGem;
        image.color = showSprite ? Color.white :
            (selected ? Color.Lerp(originalColor, Color.white, .3f) : originalColor);
        transform.localScale = Vector3.one * (selected ? 1.04f : 1f);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!eventData.dragging && eventData.button == PointerEventData.InputButton.Left)
            puzzle?.TapTile(this);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        swiped = false;
        OnDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (swiped || puzzle == null || eventData.button != PointerEventData.InputButton.Left ||
            transform.parent is not RectTransform parent) return;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.pressPosition,
                eventData.pressEventCamera, out var origin) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position,
                eventData.pressEventCamera, out var current)) return;

        Vector2 distance = current - origin;
        if (Mathf.Abs(distance.y) < puzzle.TileSpacing * .3f || Mathf.Abs(distance.y) <= Mathf.Abs(distance.x)) return;
        swiped = true;
        puzzle.SwipeTile(this, distance.y > 0f ? 1 : -1);
    }
}