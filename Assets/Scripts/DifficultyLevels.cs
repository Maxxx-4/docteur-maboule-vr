using System.Collections.Generic;
using UnityEngine;

public enum DifficultyLevel { Facile = 0, Moyen = 1, Difficile = 2 }

/// <summary>
/// Niveaux de difficulté : FACILE / MOYEN / DIFFICILE. À placer sur le GameManager.
/// Au début de chaque partie, chaque pièce est agrandie : le script cherche pour chaque pièce la plus grande taille
/// qui ne touche pas le bord de sa cavité (recherche par dichotomie avec des tests physiques), puis applique
///   Facile    : taille d'origine ;
///   Moyen     : à mi-chemin entre la taille d'origine et la taille maximale ;
///   Difficile : taille maximale moins un jeu de « gapMillimetres » mm tout autour (presque aucun espace).
/// Il règle aussi le temps et le nombre d'erreurs autorisées. Le niveau choisi est gardé après « Rejouer ».
/// </summary>
[DefaultExecutionOrder(-100)]
public class DifficultyLevels : MonoBehaviour
{
    [System.Serializable]
    public class LevelSettings
    {
        public string label = "FACILE";
        [Tooltip("Part de la marge utilisée (0 = taille d'origine, 1 = taille maximale sans toucher). Ignorée si 'Jeu Mm' > 0.")]
        [Range(0f, 1f)] public float marginUsed = 0f;
        [Tooltip("Si > 0 : la pièce est agrandie jusqu'à ne laisser que ce jeu (mm) avec le bord de sa cavité.")]
        public float gapMillimetres = 0f;
        public int maxErrors = 3;
        public float timeLimitSeconds = 240f;
    }

    public static DifficultyLevels Instance { get; private set; }

    /// <summary>Niveau choisi, gardé pendant la session (Rejouer compris).</summary>
    public static DifficultyLevel Current = DifficultyLevel.Facile;

    public static string CurrentName => Instance != null ? Instance.Settings(Current).label : Current.ToString();

    [SerializeField]
    LevelSettings[] levels =
    {
        new LevelSettings { label = "FACILE",    marginUsed = 0f,   gapMillimetres = 0f, maxErrors = 3, timeLimitSeconds = 240f },
        new LevelSettings { label = "MOYEN",     marginUsed = 0.5f, gapMillimetres = 0f, maxErrors = 3, timeLimitSeconds = 180f },
        new LevelSettings { label = "DIFFICILE", marginUsed = 1f,   gapMillimetres = 3f, maxErrors = 2, timeLimitSeconds = 150f },
    };

    [Header("Calcul de la taille maximale")]
    [Tooltip("Une pièce ne dépasse jamais ce facteur de sa taille d'origine.")]
    [SerializeField] float maxScaleFactor = 3f;
    [SerializeField] int bisectionSteps = 14;

    class PieceInfo
    {
        public BodyPart part;
        public Vector3 baseScale, basePosition;
        public Vector3 center;      // centre du collider (monde) à la taille d'origine
        public float maxScale = 1f; // plus grand facteur sans contact
        public float radius;        // demi-largeur horizontale (m), sert à convertir un jeu en facteur
        public bool computed;
    }

    readonly Dictionary<BodyPart, PieceInfo> infos = new Dictionary<BodyPart, PieceInfo>();
    readonly Collider[] hits = new Collider[256];

    public LevelSettings Settings(DifficultyLevel l) => levels[Mathf.Clamp((int)l, 0, levels.Length - 1)];

    [Header("Test dans l'éditeur")]
    [Tooltip("Coché : au lancement dans l'éditeur Unity, le niveau ci-dessous est utilisé (ignoré dans le casque).")]
    [SerializeField] bool forceLevelInEditor = false;
    [SerializeField] DifficultyLevel editorLevel = DifficultyLevel.Facile;

    void Awake()
    {
        Instance = this;
#if UNITY_EDITOR
        if (forceLevelInEditor) Current = editorLevel;
#endif
    }
    void OnDestroy() { if (Instance == this) Instance = null; }
    void OnEnable() { GameManager.GameStarted += OnGameStarted; }
    void OnDisable() { GameManager.GameStarted -= OnGameStarted; }

    /// <summary>Boutons du panneau des règles.</summary>
    public static void Select(DifficultyLevel level) { Current = level; }

    void OnGameStarted() { Apply(Current); }

    /// <summary>Règle les pièces, le temps et les erreurs pour ce niveau.</summary>
    public void Apply(DifficultyLevel level)
    {
        LevelSettings s = Settings(level);
        if (GameManager.Instance != null) GameManager.Instance.SetRules(s.timeLimitSeconds, s.maxErrors);

        Physics.SyncTransforms();
        foreach (BodyPart part in BodyPart.All.ToArray())
        {
            if (part == null) continue;
            PieceInfo info = GetInfo(part);
            float scale = 1f;
            if (s.gapMillimetres > 0f)
                scale = Mathf.Max(1f, info.maxScale - s.gapMillimetres * 0.001f / Mathf.Max(0.005f, info.radius));
            else
                scale = 1f + (info.maxScale - 1f) * s.marginUsed;
            SetScale(info, scale);
        }
        Physics.SyncTransforms();
    }

    PieceInfo GetInfo(BodyPart part)
    {
        if (infos.TryGetValue(part, out PieceInfo info) && info.computed) return info;
        info = new PieceInfo { part = part, baseScale = part.transform.localScale, basePosition = part.transform.position };
        infos[part] = info;

        Collider col = FindPieceCollider(part);
        if (col == null) { info.computed = true; return info; }
        Bounds b = col.bounds;
        info.center = b.center;
        info.radius = Mathf.Max(b.extents.x, b.extents.z);

        // dichotomie : plus grand facteur sans contact avec un bord
        float lo = 1f, hi = maxScaleFactor;
        SetScale(info, 1f);
        if (Touches(info, col))
        {
            info.maxScale = 1f;   // touche déjà un bord à la taille d'origine : on n'agrandit pas
            Debug.LogWarning("[Niveaux] " + part.name + " touche déjà un bord à sa taille d'origine (pas d'agrandissement).");
        }
        else
        {
            for (int i = 0; i < bisectionSteps; i++)
            {
                float mid = (lo + hi) * 0.5f;
                SetScale(info, mid);
                if (Touches(info, col)) hi = mid; else lo = mid;
            }
            info.maxScale = lo;
        }
        SetScale(info, 1f);
        info.computed = true;
        Debug.Log("[Niveaux] " + part.name + " : taille max x" + info.maxScale.ToString("0.000") +
                  " (rayon " + (info.radius * 100f).ToString("0.0") + " cm)");
        return info;
    }

    static Collider FindPieceCollider(BodyPart part)
    {
        foreach (Collider c in part.GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger && c is MeshCollider) return c;
        foreach (Collider c in part.GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger) return c;
        return null;
    }

    /// <summary>Agrandit la pièce autour du centre de son collider (le centre ne bouge pas).</summary>
    void SetScale(PieceInfo info, float factor)
    {
        Transform t = info.part.transform;
        t.localScale = info.baseScale * factor;
        t.position = info.center - (info.center - info.basePosition) * factor;
        Physics.SyncTransforms();
    }

    bool Touches(PieceInfo info, Collider col)
    {
        Bounds b = col.bounds;
        int n = Physics.OverlapBoxNonAlloc(b.center, b.extents + Vector3.one * 0.002f, hits, Quaternion.identity,
                                           ~0, QueryTriggerInteraction.Collide);
        Transform pt = col.transform;
        for (int i = 0; i < n; i++)
        {
            Collider other = hits[i];
            if (other == col || other.GetComponent<CavityEdge>() == null) continue;
            if (Physics.ComputePenetration(col, pt.position, pt.rotation, other, other.transform.position,
                                           other.transform.rotation, out _, out float dist) && dist > 0.0001f)
                return true;
        }
        return false;
    }
}
