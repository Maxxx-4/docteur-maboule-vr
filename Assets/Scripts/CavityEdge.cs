using UnityEngine;

/// <summary>
/// Bord métallique d'une cavité. Si la pince OU la pièce qu'elle tient le touche : lumière rouge + buzzer
/// (AlertFeedback), vibration, erreur. Le Collider doit avoir "Is Trigger" coché.
/// La pièce tenue compte aussi quand elle frotte le bord (contact qui dure) : pas seulement au premier contact.
/// </summary>
[RequireComponent(typeof(Collider))]
public class CavityEdge : MonoBehaviour
{
    [SerializeField] AudioSource buzzer;
    [SerializeField] Renderer noseRenderer;
    [SerializeField] Color alertColor = Color.red;
    [SerializeField] float cooldownSeconds = 0.8f;
    [Tooltip("Une pièce tenue qui frotte le bord ne compte que si elle bouge plus vite que ça (m/s).")]
    [SerializeField] float rubSpeed = 0.03f;
    [Tooltip("Délai (s) après la saisie avant qu'un frottement compte : on ne punit pas la prise.")]
    [SerializeField] float graceAfterGrab = 0.35f;

    static float lastHitTime = -999f;   // partagé : un seul "bip" même si la pince touche plusieurs segments du bord
    Color noseBaseColor;

    void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        if (noseRenderer != null) noseBaseColor = noseRenderer.material.color;
    }

    void OnTriggerEnter(Collider other)
    {
        OperationTool tool = other.GetComponentInParent<OperationTool>();
        if (tool == null)
        {
            // pas la pince : est-ce la pièce qu'elle tient ? (une pièce posée ou qui tombe ne compte pas)
            BodyPart part = other.GetComponentInParent<BodyPart>();
            if (part == null || !part.IsCarried) return;
            tool = part.Carrier;
        }
        Hit(tool);
    }

    void OnTriggerStay(Collider other)
    {
        // pièce tenue qui frotte le bord (ou qui touchait déjà un bord quand on l'a saisie, puis bouge)
        BodyPart part = other.GetComponentInParent<BodyPart>();
        if (part == null || !part.IsCarried) return;
        if (Time.time - part.CarriedSince < graceAfterGrab) return;
        if (part.CarriedSpeed < rubSpeed) return;
        Hit(part.Carrier);
    }

    void Hit(OperationTool tool)
    {
        if (Time.time - lastHitTime < cooldownSeconds) return;
        lastHitTime = Time.time;

        if (buzzer != null) buzzer.Play();
        if (tool != null) tool.Vibrate();
        if (AlertFeedback.Instance != null) AlertFeedback.Instance.Trigger();   // lumière rouge + buzzer
        if (noseRenderer != null)
        {
            noseRenderer.material.color = alertColor;
            CancelInvoke(nameof(ResetNose));
            Invoke(nameof(ResetNose), 0.5f);
        }
        if (GameManager.Instance != null) GameManager.Instance.RegisterError();
    }

    void ResetNose()
    {
        if (noseRenderer != null) noseRenderer.material.color = noseBaseColor;
    }
}
