using UnityEngine;

/// <summary>
/// Bord métallique d'une cavité. Si la pince OU la pièce qu'elle tient le touche : lumière rouge + buzzer
/// (AlertFeedback), vibration, erreur. Le Collider doit avoir "Is Trigger" coché.
/// </summary>
[RequireComponent(typeof(Collider))]
public class CavityEdge : MonoBehaviour
{
    [SerializeField] AudioSource buzzer;
    [SerializeField] Renderer noseRenderer;
    [SerializeField] Color alertColor = Color.red;
    [SerializeField] float cooldownSeconds = 0.8f;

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
