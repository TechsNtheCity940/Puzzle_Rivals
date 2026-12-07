using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;
using TMPro;

public class MainMenuController : MonoBehaviour
{
    [Header("Start Screen View")]
    public GameObject startScreenRoot;
    public Button startScreenTriggerButton;

    [Header("Explosion Effect")]
    public Image explosionImage;
    public AudioClip explosionSfx;

    [Header("Main Menu View")]
    public CanvasGroup mainMenuRoot;
    public Button btnPlay;
    public Button btnPractice;
    public Button btnQuit;
    public Button btnProfile;
    public Button btnStore;
    public Button btnSeasonPass;

    [Header("Practice Mode Panel")]
    public CanvasGroup practiceModeRoot;
    public Button practiceFFAButton;
    public Button practiceBVBButton;
    public Button backToMainMenuButton;

    [Header("Audio")]
    public AudioClip clickSfx;
    public AudioClip hoverSfx;

    private bool isTransitioning = false;

    private void Start()
    {
        // Initialize state
        if (startScreenRoot != null) startScreenRoot.SetActive(true);
        if (explosionImage != null)
        {
            explosionImage.gameObject.SetActive(false);
            explosionImage.transform.localScale = Vector3.one * 0.1f;
        }
        if (mainMenuRoot != null)
        {
            mainMenuRoot.alpha = 0f;
            mainMenuRoot.interactable = false;
            mainMenuRoot.blocksRaycasts = false;
        }

        EnsurePracticeControls();
        if (mainMenuRoot != null) RivalNoticePanel.Attach(mainMenuRoot.transform as RectTransform, RivalNoticeSurface.MainMenu, gate: mainMenuRoot);
        NeonMenuButton.Apply(btnPractice, "practice");
        NeonMenuButton.Apply(btnProfile, "profile");
        NeonMenuButton.Apply(btnStore, "store");
        NeonMenuButton.Apply(btnSeasonPass, "season-pass");
        NeonMenuButton.Apply(practiceFFAButton, "btnFfa", true);
        NeonMenuButton.Apply(practiceBVBButton, "btnBvb", true);
        NeonMenuButton.Apply(backToMainMenuButton, "back", true);

        // Initialize practice mode panel hidden
        if (practiceModeRoot != null)
        {
            practiceModeRoot.alpha = 0f;
            practiceModeRoot.interactable = false;
            practiceModeRoot.blocksRaycasts = false;
        }

        // Setup triggers
        if (startScreenTriggerButton != null)
        {
            startScreenTriggerButton.onClick.AddListener(TriggerExplosionTransition);
        }

        // Setup main menu buttons
        SetupButton(btnPlay, PlayGame);
        SetupButton(btnPractice, ShowPracticeModeSelection);
        SetupButton(btnQuit, QuitGame);
        SetupButton(btnProfile, () => GoToScene("Profile"));
        SetupButton(btnStore, () => GoToScene("Store"));
        SetupButton(btnSeasonPass, () => GoToScene("SeasonPass"));

        // Setup practice mode buttons
        SetupButton(practiceFFAButton, () => StartPracticeMatch(GameState.Mode.FFA));
        SetupButton(practiceBVBButton, () => StartPracticeMatch(GameState.Mode.BVB));
        SetupButton(backToMainMenuButton, HidePracticeModeSelection);

        // Play menu music
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayMenuMusic();
        }

        // Set default mode
        if (GameState.Instance != null)
        {
            GameState.Instance.currentMode = GameState.Mode.FFA;
        }
    }

    // The startup scene predates the serialized Practice controls. Keep its
    // authored menu intact and supply the missing controls at runtime.
    private void EnsurePracticeControls()
    {
        if (btnPlay == null || mainMenuRoot == null) return;
        if (btnPractice != null && practiceModeRoot != null &&
            practiceFFAButton != null && practiceBVBButton != null &&
            backToMainMenuButton != null) return;
        if (practiceModeRoot != null) return; // Do not replace an authored panel.

        if (btnPractice == null)
        {
            btnPractice = CreatePracticeButton(btnPlay.transform.parent, "PracticeButton", "PRACTICE", 320f, 100f);
            btnPractice.transform.SetSiblingIndex(btnPlay.transform.GetSiblingIndex() + 1);
        }

        var panel = new GameObject("PracticeModeScreen", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        var panelRect = (RectTransform)panel.transform;
        panelRect.SetParent(mainMenuRoot.transform.parent, false);
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color32(17, 16, 31, 255);
        practiceModeRoot = panel.GetComponent<CanvasGroup>();
        var arena = NeonMenuButton.PracticeBackdrop();
        if (arena != null)
        {
            var backdrop = new GameObject("ArenaBackdrop", typeof(RectTransform), typeof(RawImage));
            var area = (RectTransform)backdrop.transform;
            area.SetParent(panelRect, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            var image = backdrop.GetComponent<RawImage>();
            image.texture = arena;
            image.color = new Color32(112, 112, 135, 255);
            image.raycastTarget = false;
        }

        var stack = new GameObject("PracticeOptions", typeof(RectTransform), typeof(VerticalLayoutGroup));
        var stackRect = (RectTransform)stack.transform;
        stackRect.SetParent(panelRect, false);
        stackRect.anchorMin = stackRect.anchorMax = new Vector2(0.5f, 0.5f);
        stackRect.sizeDelta = new Vector2(610f, 572f);
        var layout = stack.GetComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.spacing = 22f;

        var heading = CreatePracticeLabel(stackRect, "PracticeHeading", "PRACTICE VS. BOTS", 44f);
        heading.rectTransform.sizeDelta = new Vector2(500f, 76f);
        practiceFFAButton = CreatePracticeButton(stackRect, "PracticeFFAButton", "FREE-FOR-ALL", 510f, 132f);
        practiceBVBButton = CreatePracticeButton(stackRect, "PracticeBVBButton", "BRAIN VS. BRAIN", 510f, 132f);
        backToMainMenuButton = CreatePracticeButton(stackRect, "PracticeBackButton", "BACK", 310f, 94f);
    }

    private Button CreatePracticeButton(Transform parent, string name, string label, float width, float height)
    {
        var control = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)control.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(width, height);
        var art = control.GetComponent<Image>();
        art.color = new Color32(65, 38, 102, 255);
        var button = control.GetComponent<Button>();
        button.targetGraphic = art;
        var colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color32(250, 226, 255, 255);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = new Color32(169, 136, 215, 255);
        button.colors = colors;
        var text = CreatePracticeLabel(rect, "Label", label, 36f);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(12f, 0f);
        text.rectTransform.offsetMax = new Vector2(-12f, 0f);
        return button;
    }

    private TextMeshProUGUI CreatePracticeLabel(Transform parent, string name, string label, float size)
    {
        var holder = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        holder.transform.SetParent(parent, false);
        var text = holder.GetComponent<TextMeshProUGUI>();
        text.text = label;
        var template = mainMenuRoot.GetComponentInChildren<TMP_Text>(true);
        if (template != null && template.font != null) text.font = template.font;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private void SetupButton(Button button, UnityEngine.Events.UnityAction callback)
    {
        if (button == null) return;
        button.onClick.AddListener(() =>
        {
            PlayClickSound();
            callback();
        });

        // Add hover sound if EventTrigger or pointer enter is handled
        var trigger = button.gameObject.GetComponent<UnityEngine.EventSystems.EventTrigger>();
        if (trigger == null)
        {
            trigger = button.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        }

        var entry = new UnityEngine.EventSystems.EventTrigger.Entry();
        entry.eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter;
        entry.callback.AddListener((data) => { PlayHoverSound(); });
        trigger.triggers.Add(entry);
    }

    private void TriggerExplosionTransition()
    {
        if (isTransitioning) return;
        StartCoroutine(ExplosionTransitionRoutine());
    }

    private IEnumerator ExplosionTransitionRoutine()
    {
        isTransitioning = true;

        // Play explosion SFX
        if (explosionSfx != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx(explosionSfx, 1f);
        }

        // Activate and animate explosion image
        if (explosionImage != null)
        {
            explosionImage.gameObject.SetActive(true);
            explosionImage.transform.localScale = Vector3.one * 0.1f;
            explosionImage.color = Color.white;
        }

        float duration = 0.8f;
        float elapsed = 0f;

        CanvasGroup startScreenGroup = startScreenRoot != null ? startScreenRoot.GetComponent<CanvasGroup>() : null;
        if (startScreenGroup == null && startScreenRoot != null)
        {
            startScreenGroup = startScreenRoot.AddComponent<CanvasGroup>();
        }

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;

            // Animate explosion scale and fade
            if (explosionImage != null)
            {
                // Ease out scale
                float scaleT = 1f - Mathf.Pow(1f - t, 3f);
                explosionImage.transform.localScale = Vector3.Lerp(Vector3.one * 0.1f, Vector3.one * 3f, scaleT);

                // Fade out explosion at the end
                if (t > 0.5f)
                {
                    float alphaT = (t - 0.5f) / 0.5f;
                    explosionImage.color = new Color(1f, 1f, 1f, 1f - alphaT);
                }
            }

            // Cross-fade screens
            if (startScreenGroup != null)
            {
                startScreenGroup.alpha = Mathf.Clamp01(1f - t * 2f); // Fades out faster
            }

            if (mainMenuRoot != null)
            {
                mainMenuRoot.alpha = Mathf.Clamp01(t);
            }

            yield return null;
        }

        // Clean up start screen
        if (startScreenRoot != null) startScreenRoot.SetActive(false);
        if (explosionImage != null) explosionImage.gameObject.SetActive(false);

        // Enable main menu interaction
        if (mainMenuRoot != null)
        {
            mainMenuRoot.alpha = 1f;
            mainMenuRoot.interactable = true;
            mainMenuRoot.blocksRaycasts = true;
        }

        isTransitioning = false;
    }

    private void PlayGame()
    {
        if (GameState.Instance != null)
        {
            GameState.Instance.isPracticeMode = false;
            Debug.Log("Opening mode select.");
            UnityEngine.SceneManagement.SceneManager.LoadScene("ModeSelect");
        }
    }

    private void ShowPracticeModeSelection()
    {
        if (practiceModeRoot == null) return;
        Debug.Log("Showing practice mode selection.");
        
        if (mainMenuRoot != null)
        {
            mainMenuRoot.alpha = 0f;
            mainMenuRoot.interactable = false;
            mainMenuRoot.blocksRaycasts = false;
        }
        
        if (practiceModeRoot != null)
        {
            practiceModeRoot.alpha = 1f;
            practiceModeRoot.interactable = true;
            practiceModeRoot.blocksRaycasts = true;
        }
        
        PlayClickSound();
    }

    private void HidePracticeModeSelection()
    {
        if (practiceModeRoot != null)
        {
            practiceModeRoot.alpha = 0f;
            practiceModeRoot.interactable = false;
            practiceModeRoot.blocksRaycasts = false;
        }
        
        if (mainMenuRoot != null)
        {
            mainMenuRoot.alpha = 1f;
            mainMenuRoot.interactable = true;
            mainMenuRoot.blocksRaycasts = true;
        }
        
        PlayClickSound();
    }

    private void StartPracticeMatch(GameState.Mode mode)
    {
        if (GameState.Instance != null)
        {
            Debug.Log($"Starting practice match with mode: {mode}");
            GameState.Instance.currentMode = mode;
            GameState.Instance.isPracticeMode = true;
        }

        // Load the match scene directly - will populate with bots
        UnityEngine.SceneManagement.SceneManager.LoadScene("Match");
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void GoToScene(string sceneName)
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
    }

    private void PlayClickSound()
    {
        if (clickSfx != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx(clickSfx, 0.8f);
        }
    }

    private void PlayHoverSound()
    {
        if (hoverSfx != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfx(hoverSfx, 0.5f);
        }
    }
}