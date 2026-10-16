using UnityEngine;

public class CharacterModelVisual : MonoBehaviour
{
    [Tooltip("The 3D model child (the object with the Animator).")]
    public Transform model;

    [Tooltip("Base tilt so the camera looks down at the character's head. -90 on X for a Y-up model.")]
    public Vector3 baseRotation = new Vector3(-90f, 0f, 0f);

    [Tooltip("Extra spin if the model faces the wrong way when walking (try 0, 90, 180 or -90).")]
    public float facingOffset = 0f;

    [Tooltip("How quickly the model turns to face its movement direction (degrees / second).")]
    public float turnSpeed = 720f;

    [Header("Animator (optional)")]
    public Animator animator;
    [Tooltip("Float parameter in the Animator Controller that blends idle / walk / run.")]
    public string speedParameter = "Speed";
    [Tooltip("Multiplies world speed (tiles/s) before sending it to the Animator.")]
    public float animatorSpeedScale = 1f;

    Vector3 lastPosition;
    float facingAngle;
    bool hasSpeedParameter;

    void Start()
    {
        lastPosition = transform.position;
        if (animator == null && model != null) animator = model.GetComponentInChildren<Animator>();

        if (animator != null)
        {
            animator.applyRootMotion = false;   
            foreach (var p in animator.parameters)
                if (p.name == speedParameter && p.type == AnimatorControllerParameterType.Float)
                    hasSpeedParameter = true;
        }
        ApplyRotation();
    }

    void LateUpdate()
    {
        if (model == null) return;

        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        float speed = Time.deltaTime > 0f ? new Vector2(delta.x, delta.y).magnitude / Time.deltaTime : 0f;

        if (speed > 0.05f)
        {
            float target = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f;
            facingAngle = Mathf.MoveTowardsAngle(facingAngle, target, turnSpeed * Time.deltaTime);
        }
        ApplyRotation();

        if (hasSpeedParameter) animator.SetFloat(speedParameter, speed * animatorSpeedScale);
    }

    void ApplyRotation()
    {
        if (model == null) return;
        model.rotation = Quaternion.Euler(0f, 0f, facingAngle + facingOffset) * Quaternion.Euler(baseRotation);
    }
}