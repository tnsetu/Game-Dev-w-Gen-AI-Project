using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 4f;
    public float sprintSpeed = 7f;
    public float swordWalkSpeed = 3f;
    public float swordSprintSpeed = 5.5f;

    public bool canMove = true;

    [HideInInspector] public bool botControlled;
    [HideInInspector] public Vector2 botMove;
    [HideInInspector] public bool botSprint;

    public float CurrentSpeed => HasSword
        ? (IsSprinting ? swordSprintSpeed : swordWalkSpeed)
        : (IsSprinting ? sprintSpeed : walkSpeed);

    [Header("Stamina")]
    public float maxSprintTime = 3f;
    public float rechargeDelay = 2f;
    public float rechargeTime = 3f;
    public bool showStaminaBar = true;

    [Header("Noise")]
    public float walkNoiseRadius = 2f;
    public float sprintNoiseRadius = 7f;
    public float pickupNoiseRadius = 8f;
    public float noiseInterval = 0.5f;

    public event System.Action<string> OnSwordPickedUp;

    public bool HasSword { get; private set; }
    public string SwordName { get; private set; } = "";
    public bool IsSprinting { get; private set; }
    public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
    public bool IsHidden => hidingSpotsOverlapping > 0 && !IsMoving;
    public bool IsInBush => hidingSpotsOverlapping > 0;
    public float Stamina { get; private set; }
    public float Stamina01 => maxSprintTime > 0f ? Stamina / maxSprintTime : 0f;
    public bool IsRecharging { get; private set; }

    Rigidbody2D rb;
    Vector2 moveInput;
    float noiseTimer;
    float stillTimer;
    int hidingSpotsOverlapping;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        Stamina = maxSprintTime;   
    }

    void Update()
    {
        Vector2 raw = botControlled
            ? botMove
            : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        moveInput = canMove ? Vector2.ClampMagnitude(raw, 1f).normalized : Vector2.zero;

        bool sprintKey = botControlled ? botSprint : Input.GetKey(KeyCode.LeftShift);
        bool wantsSprint = canMove && sprintKey && IsMoving;
        IsSprinting = wantsSprint && Stamina > 0f;
        UpdateStamina();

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

    void UpdateStamina()
    {
        if (IsSprinting)
        {
            Stamina = Mathf.Max(0f, Stamina - Time.deltaTime);
            if (Stamina <= 0f) IsSprinting = false;   
        }

        if (IsMoving)
        {
            stillTimer = 0f;
            IsRecharging = false;
            return;
        }

        stillTimer += Time.deltaTime;
        IsRecharging = stillTimer >= rechargeDelay && Stamina < maxSprintTime;
        if (IsRecharging)
        {
            float rate = rechargeTime > 0f ? maxSprintTime / rechargeTime : float.MaxValue;
            Stamina = Mathf.Min(maxSprintTime, Stamina + rate * Time.deltaTime);
        }
    }

    void OnGUI()
    {
        if (!showStaminaBar) return;

        const float x = 16f, y = 16f, w = 200f, h = 16f;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), Texture2D.whiteTexture);

        GUI.color = Stamina <= 0f ? Color.red
                  : IsRecharging ? Color.cyan
                  : Color.yellow;
        GUI.DrawTexture(new Rect(x, y, w * Stamina01, h), Texture2D.whiteTexture);

        GUI.color = Color.white;
        GUI.Label(new Rect(x, y + h + 2f, w, 20f),
                  IsRecharging ? "Catching your breath..." : "Stamina");
    }

    void FixedUpdate()
    {
        rb.MovePosition(rb.position + moveInput * CurrentSpeed * Time.fixedDeltaTime);
    }

    public void ResetForNewLevel()
    {
        HasSword = false;
        SwordName = "";
        canMove = true;
        Stamina = maxSprintTime;
        stillTimer = 0f;
        IsRecharging = false;
        hidingSpotsOverlapping = 0;
    }

    public void PickUpSword(string swordName)
    {
        HasSword = true;
        SwordName = swordName;
        NoiseSystem.Emit(transform.position, pickupNoiseRadius);
        OnSwordPickedUp?.Invoke(swordName);   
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