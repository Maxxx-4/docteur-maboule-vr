using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Panneau des règles affiché au lancement, DEVANT le joueur (il le suit s'il tourne la tête trop loin).
/// Il est assez proche pour être touché du doigt en jouant aux mains, et se clique au rayon des manettes.
/// Boutons : LANCER (ferme le panneau et lance la partie, en réalité mixte), TABLE + / TABLE - (hauteur de la table).
/// Après un "Rejouer", le panneau n'est plus affiché : la partie redémarre directement.
/// </summary>
public class RulesPanel : MonoBehaviour
{
    [SerializeField] Text bodyText;

    [Header("Placement devant le joueur")]
    [Tooltip("Distance (m) entre les yeux et le panneau. Assez proche pour l'atteindre avec l'index.")]
    [SerializeField] float distance = 0.6f;
    [Tooltip("Le panneau est un peu plus bas que les yeux (m), comme un pupitre.")]
    [SerializeField] float belowEyes = 0.2f;
    [Tooltip("Taille du panneau (m par pixel de l'interface).")]
    [SerializeField] float panelScale = 0.0006f;
    [Tooltip("Si le joueur tourne la tête de plus de cet angle, le panneau revient devant lui.")]
    [SerializeField] float followAngle = 40f;

    /// <summary>Ligne ajoutée aux règles par d'autres scripts (par ex. le jeu aux mains, sur la branche « mains »).</summary>
    public static string ExtraControlsLine;

    static bool dismissedOnce;   // reste vrai pendant la session (rechargements de scène compris)

    Camera cam;
    float shownAt;
    bool placed, moving;
    float shownHeight = -1f;   // hauteur de table affichée dans le texte
    Vector3 targetPos;
    Quaternion targetRot;

    void Awake()
    {
        // Clic souris dans la vue Game (test sur PC) : le Canvas a besoin d'une caméra d'événements.
        var canvas = GetComponent<Canvas>();
        if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = Camera.main;
    }

    void Start()
    {
        GameManager gm = GameManager.Instance;
        if (dismissedOnce)
        {
            gameObject.SetActive(false);
            if (gm != null && gm.CurrentState == GameManager.State.Ready) gm.StartGame();
            return;
        }

        transform.localScale = Vector3.one * panelScale;
        shownAt = Time.time;
        SetupButtons();
        RefreshText();
    }

    void SetupButtons()
    {
        Button launch = GetComponentInChildren<Button>(true);
        if (launch == null) return;
        SetLabel(launch, "LANCER");

        // deux boutons copiés sur LANCER : TABLE - à gauche, TABLE + à droite
        var launchRt = (RectTransform)launch.transform;
        var parentRt = (RectTransform)launchRt.parent;
        float h = launchRt.rect.height;
        float w = Mathf.Min(launchRt.rect.width, 360f);
        float sideW = Mathf.Min(260f, (parentRt.rect.width - w) * 0.5f - 40f);
        Vector3 center = launchRt.localPosition + (Vector3)((new Vector2(0.5f, 0.5f) - launchRt.pivot) * launchRt.rect.size);

        Place(launchRt, center, w, h);
        if (sideW < 120f) return;   // pas la place : on garde seulement LANCER
        float offset = w * 0.5f + 20f + sideW * 0.5f;
        MakeTableButton(launch, "TABLE -", -1, center + Vector3.left * offset, sideW, h);
        MakeTableButton(launch, "TABLE +", +1, center + Vector3.right * offset, sideW, h);
    }

    void MakeTableButton(Button model, string text, int direction, Vector3 localCenter, float width, float height)
    {
        Button b = Instantiate(model, model.transform.parent);
        b.name = "Bouton" + text.Replace(" ", "");
        b.onClick = new Button.ButtonClickedEvent();   // ne pas recopier l'action de LANCER
        b.onClick.AddListener(() =>
        {
            if (TableRig.Instance != null) TableRig.Instance.Step(direction);
            RefreshText();
        });
        SetLabel(b, text);
        Place((RectTransform)b.transform, localCenter, width, height);
    }

    static void Place(RectTransform rt, Vector3 localCenter, float width, float height)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);
        rt.localPosition = localCenter;
    }

    static void SetLabel(Button b, string text)
    {
        Text label = b.GetComponentInChildren<Text>(true);
        if (label != null) label.text = text;
    }

    void RefreshText()
    {
        if (TableRig.Instance != null) shownHeight = TableRig.Instance.Height;
        GameManager gm = GameManager.Instance;
        if (bodyText == null || gm == null) return;
        int minutes = Mathf.RoundToInt(gm.TimeLimitSeconds / 60f);
        string table = TableRig.Instance != null
            ? "•  Hauteur de la table : " + Mathf.RoundToInt(TableRig.Instance.Height * 100f) + " cm (TABLE + / TABLE -).\n"
            : "";
        // le texte rétrécit tout seul s'il est trop long pour le panneau
        bodyText.resizeTextForBestFit = true;
        bodyText.resizeTextMinSize = 10;
        bodyText.resizeTextMaxSize = bodyText.fontSize;
        bodyText.verticalOverflow = VerticalWrapMode.Truncate;

        bodyText.text =
            "•  Pince : grip pour la prendre, gâchette pour pincer un objet.\n" +
            (string.IsNullOrEmpty(ExtraControlsLine) ? "" : "•  " + ExtraControlsLine + "\n") +
            "•  Retire les " + gm.TotalPieces + " objets sans toucher les bords (" + gm.MaxErrors +
            " erreurs ou " + minutes + " min = perdu).\n" +
            "•  Lance-les dans le panier : bonus !\n" +
            "•  100 pts par objet, + " + gm.TimeBonusPerSecond + " pts par seconde restante, - " +
            gm.ErrorPenalty + " pts par erreur.\n" +
            table +
            "•  LANCER : la partie démarre en réalité mixte, la table devant toi.";
    }

    void Update()
    {
        // la table a changé de hauteur (boutons, Inspector) : texte à jour et panneau replacé au-dessus
        if (TableRig.Instance != null && Mathf.Abs(TableRig.Instance.Height - shownHeight) > 0.001f)
        {
            if (shownHeight >= 0f) moving = true;
            RefreshText();
        }

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null &&
            (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame))
            Close();
#endif
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Transform head = cam.transform;

        // on attend que le casque ait donné la position de la tête
        if (!placed)
        {
            if (Time.time - shownAt < 0.25f) return;
            ComputeTarget(head);
            transform.SetPositionAndRotation(targetPos, targetRot);
            placed = true;
            return;
        }

        // le joueur a tourné la tête : le panneau revient doucement devant lui
        Vector3 toPanel = transform.position - head.position; toPanel.y = 0f;
        Vector3 look = head.forward; look.y = 0f;
        if (!moving && look.sqrMagnitude > 0.01f && Vector3.Angle(look, toPanel) > followAngle) moving = true;
        if (moving)
        {
            ComputeTarget(head);
            float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPos, k),
                                             Quaternion.Slerp(transform.rotation, targetRot, k));
            if (Vector3.Distance(transform.position, targetPos) < 0.01f) moving = false;
        }
    }

    void ComputeTarget(Transform head)
    {
        Vector3 forward = head.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = head.up; forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();
        targetPos = head.position + forward * distance + Vector3.down * belowEyes;

        // le bas du panneau reste au-dessus de la table (sinon il rentre dans le patient)
        if (TableRig.Instance != null)
        {
            float halfHeight = ((RectTransform)transform).rect.height * panelScale * 0.5f;
            targetPos.y = Mathf.Max(targetPos.y, TableRig.Instance.Height + 0.12f + halfHeight);
        }
        targetRot = Quaternion.LookRotation(targetPos - head.position, Vector3.up);   // face au regard
    }

    /// <summary>Branché sur le bouton LANCER. Ferme le panneau et lance la partie.</summary>
    public void Close()
    {
        dismissedOnce = true;
        gameObject.SetActive(false);
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.CurrentState == GameManager.State.Ready) gm.StartGame();
    }
}
