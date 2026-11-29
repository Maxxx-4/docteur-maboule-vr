using UnityEngine;

/// <summary>
/// Panier posé au sol : on y lance les objets retirés du patient pour gagner des points en bonus.
/// Le panier se construit tout seul au lancement (parois, fond, étiquette) : il suffit de placer cet objet
/// dans la scène et de régler sa taille ici. Dans la vue Scene, sa forme est dessinée en orange.
/// Une pièce ne rapporte le bonus qu'une seule fois, et seulement pendant la partie.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class Basket : MonoBehaviour
{
    [Header("Score")]
    [Tooltip("Points gagnés pour chaque objet qui tombe dans le panier.")]
    [SerializeField] int pointsPerObject = 50;

    [Header("Forme")]
    [SerializeField] float radius = 0.22f;
    [SerializeField] float height = 0.4f;
    [SerializeField] float wallThickness = 0.015f;
    [SerializeField] int wallSegments = 18;
    [SerializeField] Color color = new Color(0.95f, 0.55f, 0.12f);
    [SerializeField] Color flashColor = new Color(0.3f, 1f, 0.4f);

    Renderer[] wallRenderers;
    TextMesh label;
    float flashUntil;

    void Awake()
    {
        // zone de détection : l'intérieur du panier
        var zone = GetComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.center = new Vector3(0f, height * 0.4f, 0f);
        zone.size = new Vector3(radius * 1.5f, height * 0.7f, radius * 1.5f);

        Build();
    }

    void Build()
    {
        wallRenderers = new Renderer[wallSegments + 1];

        // parois : des lattes posées en cercle (chacune a son collider : les objets rebondissent dessus)
        float segWidth = 2f * Mathf.PI * radius / wallSegments * 1.08f;
        for (int i = 0; i < wallSegments; i++)
        {
            float a = i * 360f / wallSegments;
            Quaternion rot = Quaternion.Euler(0f, a, 0f);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Paroi";
            wall.transform.SetParent(transform, false);
            wall.transform.localRotation = rot;
            wall.transform.localPosition = rot * new Vector3(0f, height * 0.5f, radius);
            wall.transform.localScale = new Vector3(segWidth, height, wallThickness);
            wallRenderers[i] = wall.GetComponent<Renderer>();
            wallRenderers[i].material.color = color;
        }

        // fond (visuel rond + collider plat)
        GameObject bottom = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        bottom.name = "Fond";
        Destroy(bottom.GetComponent<Collider>());
        bottom.transform.SetParent(transform, false);
        bottom.transform.localPosition = new Vector3(0f, 0.01f, 0f);
        bottom.transform.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);
        bottom.AddComponent<BoxCollider>().size = new Vector3(1f / 1.42f, 2f, 1f / 1.42f);   // carré inscrit dans le disque
        wallRenderers[wallSegments] = bottom.GetComponent<Renderer>();
        wallRenderers[wallSegments].material.color = color * 0.8f;

        // étiquette au-dessus du panier
        var labelGo = new GameObject("Etiquette");
        labelGo.transform.SetParent(transform, false);
        labelGo.transform.localPosition = new Vector3(0f, height + 0.12f, 0f);
        label = labelGo.AddComponent<TextMesh>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        labelGo.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.characterSize = 0.01f;
        label.fontSize = 60;
        label.color = Color.white;
        RefreshLabel();
    }

    void LateUpdate()
    {
        // l'étiquette se tourne vers le joueur
        Camera cam = Camera.main;
        if (label != null && cam != null)
        {
            Vector3 dir = label.transform.position - cam.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) label.transform.rotation = Quaternion.LookRotation(dir);
        }

        // fin du flash vert
        if (flashUntil > 0f && Time.time > flashUntil)
        {
            flashUntil = 0f;
            SetColor(color);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        BodyPart part = other.GetComponentInParent<BodyPart>();
        if (part == null || part.IsCarried || part.InBasket) return;
        if (GameManager.Instance == null || !GameManager.Instance.RegisterBasket(pointsPerObject)) return;

        part.MarkInBasket();
        if (AlertFeedback.Instance != null) AlertFeedback.Instance.PlayBasket();
        SetColor(flashColor);
        flashUntil = Time.time + 0.6f;
        RefreshLabel();
    }

    void SetColor(Color c)
    {
        if (wallRenderers == null) return;
        for (int i = 0; i < wallRenderers.Length; i++)
            if (wallRenderers[i] != null) wallRenderers[i].material.color = i == wallRenderers.Length - 1 ? c * 0.8f : c;
    }

    void RefreshLabel()
    {
        if (label == null) return;
        int count = GameManager.Instance != null ? GameManager.Instance.BasketCount : 0;
        label.text = "PANIER  +" + pointsPerObject + " pts\n" + count + " objet" + (count > 1 ? "s" : "");
    }

    // forme du panier dans la vue Scene (avant de lancer le jeu)
    void OnDrawGizmos()
    {
        Gizmos.color = color;
        Gizmos.matrix = transform.localToWorldMatrix;
        const int n = 24;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
            Vector3 p0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)) * radius;
            Vector3 p1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1)) * radius;
            Gizmos.DrawLine(p0, p1);
            Gizmos.DrawLine(p0 + Vector3.up * height, p1 + Vector3.up * height);
            if (i % 6 == 0) Gizmos.DrawLine(p0, p0 + Vector3.up * height);
        }
    }
}
