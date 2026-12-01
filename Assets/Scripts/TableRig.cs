using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hauteur de la table réglable, pour les petits comme pour les grands. À placer sur la Table.
/// - Dans l'Inspector : champ « Table Height » (hauteur du dessus de la table, en mètres).
/// - En jeu : boutons TABLE + / TABLE - sur le panneau des règles (avant de lancer la partie).
/// Le patient, les pièces, la pince et le tableau des scores montent et descendent avec la table.
/// Le réglage fait en jeu est gardé quand on clique sur Rejouer.
/// Taille de la scène : au lancement, la table, le patient, les pièces, la pince et le panier sont réduits
/// (« Scene Scale », 0,6 = 60 %) autour du pied de la table. Les panneaux de texte gardent leur taille.
/// </summary>
[DefaultExecutionOrder(-200)]   // avant BodyPart : les pièces mémorisent leur position après le réglage
public class TableRig : MonoBehaviour
{
    public static TableRig Instance { get; private set; }

    [Tooltip("Taille de la scène (table, patient, pièces, pince, panier). 1 = taille d'origine, 0,6 = 60 %.")]
    [Range(0.3f, 1f)]
    [SerializeField] float sceneScale = 0.8f;

    [Tooltip("Hauteur du dessus de la table (m) AVANT réduction de la scène. 0,90 m = hauteur d'origine du jeu.")]
    [Range(0.5f, 1.3f)]
    [SerializeField] float tableHeight = 0.9f;

    [Tooltip("Pas des boutons TABLE + / TABLE - en jeu (m).")]
    [SerializeField] float stepInGame = 0.05f;

    [Tooltip("Objets qui suivent la table. Laisser vide : patient, pièces, pince et tableau des scores sont trouvés tout seuls.")]
    [SerializeField] List<Transform> movesWithTable = new List<Transform>();

    static float? heightSetInGame;

    /// <summary>Facteur de taille appliqué à la scène (1 tant que la table n'a pas été réduite).</summary>
    public static float SceneScale { get; private set; } = 1f;
    /// <summary>Point autour duquel la scène a été réduite (pied de la table).</summary>
    public static Vector3 ScalePivot { get; private set; }   // réglage fait avec les boutons, gardé pendant la session (Rejouer compris)

    Renderer tableRenderer;

    /// <summary>Hauteur actuelle du dessus de la table (m).</summary>
    public float Height => tableRenderer != null ? tableRenderer.bounds.max.y : tableHeight;

    void Awake()
    {
        Instance = this;
        tableRenderer = GetComponent<Renderer>();
        if (movesWithTable.Count == 0) FindObjectsOnTable();
        ApplySceneScale();
        SetHeight(heightSetInGame ?? tableHeight * sceneScale);
    }

    /// <summary>Réduit la table et tout ce qui va avec, autour du pied de la table (le sol ne bouge pas).</summary>
    void ApplySceneScale()
    {
        SceneScale = 1f;
        if (tableRenderer == null || Mathf.Approximately(sceneScale, 1f)) return;
        Bounds b = tableRenderer.bounds;
        Vector3 pivot = new Vector3(b.center.x, b.min.y, b.center.z);
        ScalePivot = pivot;
        SceneScale = sceneScale;

        var targets = new HashSet<Transform>(movesWithTable) { transform };
        foreach (Basket basket in FindObjectsByType<Basket>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            targets.Add(basket.transform.root);

        foreach (Transform t in targets)
        {
            if (t == null) continue;
            t.position = pivot + (t.position - pivot) * sceneScale;
            if (t.GetComponent<Canvas>() == null) t.localScale *= sceneScale;   // texte : même taille, juste rapproché
        }
        foreach (BodyPart part in FindObjectsByType<BodyPart>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            part.ScaleDistances(sceneScale);
        Physics.SyncTransforms();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Changer « Table Height » dans l'Inspector pendant le Play mode déplace la table tout de suite.
    void OnValidate()
    {
        if (Application.isPlaying && tableRenderer != null)
        {
            heightSetInGame = null;
            SetHeight(tableHeight * sceneScale);
        }
    }

    [ContextMenu("Table + (comme le bouton TABLE +)")]
    void StepUp() { Step(+1); }

    [ContextMenu("Table - (comme le bouton TABLE -)")]
    void StepDown() { Step(-1); }

    /// <summary>Bouton TABLE + / TABLE - : seulement avant le début de la partie.</summary>
    public void Step(int direction)
    {
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.CurrentState != GameManager.State.Ready) return;
        heightSetInGame = Mathf.Clamp(Height + direction * stepInGame, 0.5f, 1.3f);
        SetHeight(heightSetInGame.Value);
    }

    void SetHeight(float newHeight)
    {
        if (tableRenderer == null) return;
        Bounds b = tableRenderer.bounds;
        float oldTop = b.max.y, bottom = b.min.y;
        newHeight = Mathf.Clamp(newHeight, 0.5f, 1.3f);
        if (Mathf.Abs(newHeight - oldTop) < 0.001f || oldTop - bottom < 0.01f) return;

        // la table s'étire vers le haut (son pied reste au sol)
        float k = (newHeight - bottom) / (oldTop - bottom);
        Vector3 s = transform.localScale;
        transform.localScale = new Vector3(s.x, s.y * k, s.z);
        Vector3 p = transform.position;
        transform.position = new Vector3(p.x, bottom + (p.y - bottom) * k, p.z);

        // tout ce qui est posé dessus suit
        Vector3 delta = Vector3.up * (newHeight - oldTop);
        foreach (Transform t in movesWithTable)
        {
            if (t == null) continue;
            t.position += delta;
            foreach (BodyPart part in t.GetComponentsInChildren<BodyPart>(true)) part.ShiftHome(delta);
        }
    }

    void FindObjectsOnTable()
    {
        var found = new HashSet<Transform>();
        foreach (CavityEdge edge in FindObjectsByType<CavityEdge>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            found.Add(edge.transform.root);                                     // le patient
        foreach (BodyPart part in FindObjectsByType<BodyPart>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            found.Add(part.transform.root);                                     // les pièces
        foreach (PinceGrabber pince in FindObjectsByType<PinceGrabber>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            found.Add(pince.transform.root);                                    // la pince
        foreach (ScoreboardUI board in FindObjectsByType<ScoreboardUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            found.Add(board.transform.root);                                    // le tableau des scores
        found.Remove(transform);
        movesWithTable.AddRange(found);
    }
}
