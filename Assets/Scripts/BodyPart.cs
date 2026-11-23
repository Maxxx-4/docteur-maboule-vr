using UnityEngine;

/// <summary>
/// Pièce à retirer (ex. cœur, os...). Elle n'est PAS saisie à la main : seule la pince peut la prendre
/// (voir PinceGrabber). La pince la saisit directement sur son mesh (collider convexe généré depuis le mesh,
/// pas de zone de détection ni de poignée). Quand elle est assez loin de sa cavité, elle compte comme extraite.
/// </summary>
public class BodyPart : MonoBehaviour
{
    [SerializeField] int points = 100;
    [Tooltip("Distance (m) à partir de laquelle la pièce est considérée comme retirée.")]
    [SerializeField] float extractDistance = 0.15f;
    [SerializeField] AudioSource successSound;

    Vector3 homePosition;
    bool extracted;
    Rigidbody rb;

    /// <summary>Vrai tant que la pince tient la pièce.</summary>
    public bool IsCarried { get; private set; }

    /// <summary>Pince qui tient la pièce (pour la vibration quand la pièce touche un bord).</summary>
    public OperationTool Carrier { get; set; }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        UseMeshCollider();
    }

    /// <summary>
    /// Remplace le collider primitif (sphère, boîte...) par un MeshCollider convexe fait avec le mesh de la pièce :
    /// la pince et les bords de cavité réagissent alors à la vraie forme de l'objet.
    /// </summary>
    void UseMeshCollider()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null) mf = GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        GameObject go = mf.gameObject;
        foreach (Collider c in go.GetComponents<Collider>())
            if (!(c is MeshCollider)) c.enabled = false;

        MeshCollider mc = go.GetComponent<MeshCollider>();
        if (mc == null) mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mf.sharedMesh;
        mc.convex = true;   // obligatoire pour ClosestPoint et pour un Rigidbody
    }

    void Start()
    {
        homePosition = transform.position;
    }

    /// <summary>Appelé par la pince quand elle se ferme sur la pièce.</summary>
    public void PickUp(OperationTool carrier = null)
    {
        IsCarried = true;
        Carrier = carrier;
        if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
    }

    /// <summary>Appelé par la pince quand elle s'ouvre : la pièce tombe.</summary>
    public void Release()
    {
        IsCarried = false;
        Carrier = null;
        if (rb != null) { rb.isKinematic = false; rb.useGravity = true; }
    }

    void Update()
    {
        if (extracted) return;
        // Ne compte que pendant la partie (pas pendant l'écran des règles ni après la fin)
        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameManager.State.Playing) return;
        if (Vector3.Distance(transform.position, homePosition) < extractDistance) return;

        extracted = true;
        if (successSound != null) successSound.Play();
        if (GameManager.Instance != null) GameManager.Instance.RegisterPieceRemoved(points);
    }
}
