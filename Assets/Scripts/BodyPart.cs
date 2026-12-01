using System.Collections.Generic;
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

    /// <summary>Toutes les pièces de la scène (pour savoir si la pince en tient encore une).</summary>
    public static readonly List<BodyPart> All = new List<BodyPart>();

    /// <summary>Vrai une fois la pièce tombée dans le panier (elle ne rapporte le bonus qu'une fois).</summary>
    public bool InBasket { get; private set; }

    /// <summary>Vrai tant que la pince tient la pièce.</summary>
    public bool IsCarried { get; private set; }

    /// <summary>Pince qui tient la pièce (pour la vibration quand la pièce touche un bord).</summary>
    public OperationTool Carrier { get; set; }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        UseMeshCollider();
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    /// <summary>Vrai si la pince tient une pièce en ce moment.</summary>
    public static bool AnyCarried()
    {
        foreach (BodyPart p in All) if (p.IsCarried) return true;
        return false;
    }

    /// <summary>Appelé par le panier quand la pièce tombe dedans.</summary>
    public void MarkInBasket() { InBasket = true; }

    /// <summary>Appelé par TableRig quand la scène est réduite : la distance « pièce retirée » suit la taille.</summary>
    public void ScaleDistances(float factor) { extractDistance *= factor; }

    /// <summary>Appelé par TableRig quand la table monte ou descend : la cavité de la pièce bouge avec.</summary>
    public void ShiftHome(Vector3 delta) { homePosition += delta; }

    /// <summary>
    /// Remplace le collider primitif (sphère, boîte...) par un MeshCollider convexe fait avec le mesh de la pièce :
    /// la pince et les bords de cavité réagissent alors à la vraie forme de l'objet.
    /// </summary>
    void UseMeshCollider()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null) mf = GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        // Mesh illisible dans un build (Read/Write désactivé à l'import) : on garde le collider simple, sinon la pièce n'aurait aucun collider
        if (!mf.sharedMesh.isReadable) return;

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
        CarriedSince = Time.time;
        Carrier = carrier;
        if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
    }

    /// <summary>
    /// Appelé par la pince quand elle s'ouvre : la pièce tombe (gravité), avec la vitesse de la pince
    /// au moment du relâchement (lancer). Sans vitesse, elle tombe simplement.
    /// </summary>
    public void Release(Vector3 velocity = default)
    {
        IsCarried = false;
        Carrier = null;
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.linearVelocity = Vector3.ClampMagnitude(velocity, 6f);
        }
    }

    /// <summary>Instant où la pince a saisi la pièce.</summary>
    public float CarriedSince { get; private set; }

    /// <summary>Vitesse (m/s) de la pièce tenue, lissée. Sert à ne compter un frottement que si elle bouge.</summary>
    public float CarriedSpeed { get; private set; }

    Vector3 lastPos;

    void FixedUpdate()
    {
        float inst = IsCarried ? (transform.position - lastPos).magnitude / Mathf.Max(Time.fixedDeltaTime, 0.0001f) : 0f;
        CarriedSpeed = Mathf.Lerp(CarriedSpeed, inst, 0.3f);
        lastPos = transform.position;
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
