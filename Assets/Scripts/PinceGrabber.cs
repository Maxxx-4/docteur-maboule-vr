using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// La pince, comme dans le vrai jeu : ses deux branches sont écartées au repos. On serre la GÂCHETTE :
/// les branches se referment et pincent l'objet dont le MESH touche la pointe (pas de zone de détection, pas de
/// poignée : l'objet reste où il a été pincé). On relâche la gâchette : les mâchoires s'ouvrent et l'objet tombe.
/// Lâcher la pince (grip) l'ouvre aussi. À placer sur la racine de la pince (avec XRGrabInteractable).
/// </summary>
public class PinceGrabber : MonoBehaviour
{
    [Header("Références")]
    [SerializeField] Transform tipPoint;
    [SerializeField] Transform branchLeft;
    [SerializeField] Transform branchRight;

    [Header("Mâchoires")]
    [Tooltip("Angle (degrés) de chaque branche quand la pince est ouverte.")]
    [SerializeField] float openAngle = 7f;
    [Tooltip("Vitesse d'ouverture / fermeture (degrés par seconde).")]
    [SerializeField] float jawSpeed = 140f;
    [Tooltip("Longueur d'une branche (m), du pivot à la pointe.")]
    [SerializeField] float jawLength = 0.1165f;
    [Tooltip("Demi-écart entre les branches fermées (m).")]
    [SerializeField] float jawInnerOffset = 0.0013f;
    [Tooltip("Épaisseur de l'objet pincé (m) : les mâchoires s'arrêtent dessus.")]
    [SerializeField] float handleThickness = 0.008f;

    [Header("Saisie")]
    [Tooltip("Distance max (m) entre la pointe de la pince et le MESH de l'objet pour le pincer (quasi contact).")]
    [SerializeField] float grabDistance = 0.022f;

    XRGrabInteractable grab;
    OperationTool tool;
    Quaternion restLeft, restRight;
    float jawAngle;          // angle actuel de chaque branche (degrés)
    bool closed;
    BodyPart carried;
    Vector3 carriedLocalPos;   // dans le repère de tipPoint
    Quaternion carriedLocalRot;
    float pinchedAngle;
    Vector3 lastTipPos;        // pour estimer la vitesse de la pointe (lancer à la sortie de la pince)
    Vector3 tipVelocity;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        tool = GetComponent<OperationTool>();
        if (branchLeft != null) restLeft = branchLeft.localRotation;
        if (branchRight != null) restRight = branchRight.localRotation;
        jawAngle = openAngle;
        ApplyJaws();
        if (tipPoint != null) lastTipPos = tipPoint.position;

        if (grab != null)
        {
            // "Activate" = gâchette de la manette qui tient la pince (clic gauche dans le simulateur)
            grab.activated.AddListener(_ => SetClosed(true));
            grab.deactivated.AddListener(_ => SetClosed(false));
            // lâcher la pince (grip relâché) l'ouvre aussi
            grab.selectExited.AddListener(_ => SetClosed(false));
        }
    }

    void Update()
    {
        float target = !closed ? openAngle : (carried != null ? pinchedAngle : 0f);
        jawAngle = Mathf.MoveTowards(jawAngle, target, jawSpeed * Time.deltaTime);
        ApplyJaws();
    }

    void ApplyJaws()
    {
        // branche droite : +x local, gauche : -x local. Un angle positif les écarte.
        if (branchRight != null) branchRight.localRotation = restRight * Quaternion.AngleAxis(jawAngle, Vector3.up);
        if (branchLeft != null) branchLeft.localRotation = restLeft * Quaternion.AngleAxis(-jawAngle, Vector3.up);
    }

    void LateUpdate()
    {
        // L'objet suit la pointe (sans devenir enfant : le bord de cavité ne doit réagir qu'à la pince et à l'objet tenu)
        if (carried != null && tipPoint != null)
        {
            carried.transform.SetPositionAndRotation(
                tipPoint.TransformPoint(carriedLocalPos),
                tipPoint.rotation * carriedLocalRot);
        }

        // vitesse lissée de la pointe : l'objet relâché part avec (vrai lancer, la gravité fait le reste)
        if (tipPoint != null && Time.deltaTime > 0f)
        {
            Vector3 v = (tipPoint.position - lastTipPos) / Time.deltaTime;
            tipVelocity = Vector3.Lerp(tipVelocity, v, 0.35f);
            lastTipPos = tipPoint.position;
        }
    }

    public void SetClosed(bool value)
    {
        if (closed == value) return;
        closed = value;
        if (closed) { if (tool != null) tool.Vibrate(0.25f, 0.08f); TryPickUp(); }
        else Drop();
    }

    [ContextMenu("Test : fermer la pince")]
    void TestClose() { SetClosed(true); }

    [ContextMenu("Test : ouvrir la pince")]
    void TestOpen() { SetClosed(false); }

    void TryPickUp()
    {
        if (carried != null || tipPoint == null) return;

        BodyPart best = null;
        float bestDist = grabDistance;
        foreach (Collider col in Physics.OverlapSphere(tipPoint.position, grabDistance + 0.01f))
        {
            BodyPart part = col.GetComponentInParent<BodyPart>();
            if (part == null || part.IsCarried || !col.enabled) continue;
            // distance entre la pointe et le point le plus proche du mesh (0 si la pointe est dans l'objet)
            Vector3 closest = col is MeshCollider mc && !mc.convex ? col.bounds.ClosestPoint(tipPoint.position)
                                                                    : col.ClosestPoint(tipPoint.position);
            float d = Vector3.Distance(closest, tipPoint.position);
            if (d <= bestDist) { bestDist = d; best = part; }
        }
        if (best == null) return;

        carried = best;
        carried.PickUp(tool);
        // l'objet reste exactement là où il a été pincé
        carriedLocalPos = tipPoint.InverseTransformPoint(best.transform.position);
        carriedLocalRot = Quaternion.Inverse(tipPoint.rotation) * best.transform.rotation;

        // angle où les mâchoires touchent l'objet
        float half = Mathf.Max(0f, handleThickness * 0.5f - jawInnerOffset);
        pinchedAngle = Mathf.Asin(Mathf.Clamp01(half / jawLength)) * Mathf.Rad2Deg;

        if (tool != null) tool.Vibrate(0.6f, 0.15f);
    }

    void Drop()
    {
        if (carried == null) return;
        carried.Release(tipVelocity);
        carried = null;
    }
}
