using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

public class StoreUI : MonoBehaviour
{
    public static StoreUI Instance;

    public GameObject panel;
    public Transform itemContainer;
    public GameObject itemPrefab;

    public Button bannersTab;
    public Button framesTab;
    public Button avatarsTab;
    public Button bundlesTab;

    private ItemType currentType = ItemType.Banner;
    private bool showingBundles = false;

    private void Awake()
    {
        if (Instance == null) Instance = this;
    }

    public void Open()
    {
        panel.SetActive(true);
        ShowCategory(ItemType.Banner);
    }

    public void Close()
    {
        panel.SetActive(false);
    }

    public void ShowCategory(int typeIndex) => ShowCategory((ItemType)typeIndex);

    public void ShowCategory(ItemType type)
    {
        currentType = type;
        showingBundles = false;
        Refresh();
    }

    public void ShowBundles()
    {
        showingBundles = true;
        Refresh();
    }

    public void Refresh()
    {
        if (StoreManager.Instance == null) return;

        foreach (Transform child in itemContainer) Destroy(child.gameObject);

        var config = StoreManager.Instance.config;

        if (showingBundles)
        {
            foreach (var bundle in config.bundles)
            {
                CreateBundleUI(bundle);
            }
        }
        else
        {
            foreach (var item in config.singleItems)
            {
                if (item.type == currentType)
                {
                    CreateItemUI(item);
                }
            }
        }
    }

    private void CreateItemUI(CustomizationItem item)
    {
        GameObject go = Instantiate(itemPrefab, itemContainer);
        go.name = item.itemName;
        
        var icon = go.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
        var nameText = go.transform.Find("Name").GetComponent<TextMeshProUGUI>();
        var priceText = go.transform.Find("Price").GetComponent<TextMeshProUGUI>();
        var buyBtn = go.GetComponent<Button>();

        icon.sprite = item.icon;
        nameText.text = item.itemName;
        priceText.text = item.coinPrice > 0 ? $"{item.coinPrice} Coins" : $"{item.gemPrice} Gems";

        buyBtn.onClick.AddListener(() => {
            if (item.coinPrice > 0) StoreManager.Instance.PurchaseItemWithCoins(item);
            else StoreManager.Instance.PurchaseItemWithGems(item);
            Refresh();
        });
    }

    private void CreateBundleUI(StoreBundle bundle)
    {
        GameObject go = Instantiate(itemPrefab, itemContainer);
        go.name = bundle.bundleName;

        var nameText = go.transform.Find("Name").GetComponent<TextMeshProUGUI>();
        var priceText = go.transform.Find("Price").GetComponent<TextMeshProUGUI>();
        var buyBtn = go.GetComponent<Button>();

        nameText.text = bundle.bundleName;
        priceText.text = bundle.usdPrice > 0 ? $"${bundle.usdPrice}" : "Free";

        buyBtn.onClick.AddListener(() => {
            StoreManager.Instance.PurchaseBundle(bundle);
            Refresh();
        });
    }
}
