using UnityEngine;
using UnityEngine.Audio;

public class MusicManager : MonoBehaviour
{
    [Header("Music")]
    public AudioClip music;
    [Range(0f, 1f)] public float volume = 0.5f;

    [Header("Speed")]
    [Range(0f, 1f)] public float intensity = 0.5f;
    public float maxSpeed = 1.5f;
    public float changeRate = 0.15f;

    [Header("Pitch")]
    public AudioMixer mixer;
    public string pitchShifterParameter = "MusicPitchShift";

    AudioSource source;
    EnemyAI enemy;
    float targetSpeed = 1f;

    public float CurrentSpeed => source != null ? source.pitch : 1f;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        if (source == null) source = gameObject.AddComponent<AudioSource>();
        source.clip = music;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = volume;
    }

    void Start()
    {
        if (music != null) source.Play();
    }

    void Update()
    {
        if (enemy == null || !enemy.isActiveAndEnabled) enemy = FindAnyObjectByType<EnemyAI>();

        if (enemy != null) targetSpeed = SpeedFor(enemy);

        float speed = Mathf.MoveTowards(source.pitch, targetSpeed, changeRate * Time.deltaTime);
        source.pitch = speed;
        if (mixer != null) mixer.SetFloat(pitchShifterParameter, 1f / speed);   
    }

    float SpeedFor(EnemyAI e)
    {
        float baseSpeed = Mathf.Max(0.01f, e.patrolSpeed);
        float Boost(float stateSpeed) =>
            Mathf.Clamp(1f + (stateSpeed / baseSpeed - 1f) * intensity, 1f, maxSpeed);

        float chase = Boost(e.chaseSpeed);

        switch (e.CurrentState)
        {
            case EnemyState.Patrol: return 1f;
            case EnemyState.Investigate: return Mathf.Min(Boost(e.investigateSpeed), chase);
            case EnemyState.Search: return Mathf.Min(Boost(e.searchSpeed), chase);
            case EnemyState.Chase: return chase;
            case EnemyState.Flee: return chase;   
            default: return targetSpeed;   
        }
    }
}