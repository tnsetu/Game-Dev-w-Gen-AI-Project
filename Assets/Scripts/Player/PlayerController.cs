using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float defaultWalkSpeed = 4f;
    public float defaultSprintSpeed = 7f;
    public float swordWalkSpeed = 3f;
    public float swordSprintSpeed = 5.5f;

    public bool canMove = true;

    public float CurrentSpeed => HasSword
        ? (IsSprinting ? swordSprintSpeed : swordWalkSpeed)
        : (IsSprinting ? defaultSprintSpeed : defaultWalkSpeed);

    [Header("Noise")]
    public float walkNoiseRadius = 2f;
    public float sprintNoiseRadius = 7f;
    public float pickupNoiseRadius = 8f;
    public float noiseInterval = 0.5f;

    public bool HasSword { get; private set; }
    public string SwordName { get; private set; } = "";
    public bool IsSprinting { get; private set; }
    public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
    public bool IsHidden => hidingSpotsOverlapping > 0 && !IsMoving;

    Rigidbody2D rb;
    Vector2 moveInput;
    float noiseTimer;
    int hidingSpotsOverlapping;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
    }

    void Update()
    {
        moveInput = canMove
            ? new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")).normalized
            : Vector2.zero;
        IsSprinting = canMove && Input.GetKey(KeyCode.LeftShift) && IsMoving;

        if (IsMoving)
        {
            noiseTimer -= Time.deltaTime;
            if (noiseTimer <= 0f)
            {
                noiseTimer = noiseInterval;
                NoiseSystem.Emit(transform.position, IsSprinting ? sprintNoiseRadius : walkNoiseRadius);
            }
        }
    }

    void FixedUpdate()
    {
        rb.MovePosition(rb.position + moveInput * CurrentSpeed * Time.fixedDeltaTime);
    }

    public void PickUpSword(string swordName)
    {
        HasSword = true;
        SwordName = swordName;
        NoiseSystem.Emit(transform.position, pickupNoiseRadius);
        Debug.Log($"You discard your silly old dagger and take the {swordName}!");
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponent<HidingSpot>() != null) hidingSpotsOverlapping++;
    }

    void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponent<HidingSpot>() != null)
            hidingSpotsOverlapping = Mathf.Max(0, hidingSpotsOverlapping - 1);
    }
}