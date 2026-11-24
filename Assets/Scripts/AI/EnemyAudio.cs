using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(EnemyAI))]
public class EnemyAudio : MonoBehaviour
{
    [Serializable]
    public class StateSound
    {
        public EnemyState state;
        [Tooltip("One is picked at random each time. Leave empty for silence in this state.")]
        public AudioClip[] clips;
        [Tooltip("Loop the clip for as long as the enemy stays in this state (e.g. a chase growl).")]
        public bool loop;
        [Tooltip("Not looping: replay a new random clip every this many seconds while in the state " +
                 "(e.g. patrol grunts). 0 = play once on entering the state.")]
        public float repeatEvery;
        [Range(0f, 1f)] public float volume = 1f;
    }

    [Header("Sounds per state")]
    public List<StateSound> sounds = new List<StateSound>
    {
        new StateSound { state = EnemyState.Patrol,      repeatEvery = 6f, volume = 0.5f },
        new StateSound { state = EnemyState.Investigate, volume = 0.8f },
        new StateSound { state = EnemyState.Chase,       loop = true, volume = 1f },
        new StateSound { state = EnemyState.Search,      repeatEvery = 4f, volume = 0.7f },
        new StateSound { state = EnemyState.Flee,        volume = 1f },
        new StateSound { state = EnemyState.Hide,        repeatEvery = 5f, volume = 0.6f },
        new StateSound { state = EnemyState.Attack,      volume = 1f },
    };

    [Header("Hearing distance (tiles)")]
    [Tooltip("Full volume when the player is this close.")]
    public float fullVolumeDistance = 3f;
    [Tooltip("Silent beyond this distance.")]
    public float hearingDistance = 14f;

    [Header("Variation")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.08f;

    [Header("Inside the house")]
    [Tooltip("Muffle Hide-state sounds as if heard through the door.")]
    public bool muffleWhileHiding = true;
    public float muffledCutoff = 900f;

    EnemyAI enemy;
    AudioSource source;
    AudioLowPassFilter lowPass;
    StateSound current;
    EnemyState? lastState;
    float repeatTimer;
    float stateVolume = 1f;

    void Awake()
    {
        enemy = GetComponent<EnemyAI>();

        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;   

        lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = 22000f;
    }

    void OnEnable()
    {
        lastState = null;   
    }

    void Update()
    {
        if (enemy.CurrentState != lastState)
        {
            lastState = enemy.CurrentState;
            EnterState(enemy.CurrentState);
        }

        if (current != null && !current.loop && current.repeatEvery > 0f)
        {
            repeatTimer -= Time.deltaTime;
            if (repeatTimer <= 0f)
            {
                repeatTimer = current.repeatEvery * UnityEngine.Random.Range(0.8f, 1.2f);
                PlayRandom(current, false);
            }
        }

        source.volume = stateVolume * DistanceVolume();
    }

    void EnterState(EnemyState state)
    {
        source.Stop();
        current = sounds.Find(s => s.state == state);
        lowPass.cutoffFrequency = (muffleWhileHiding && state == EnemyState.Hide) ? muffledCutoff : 22000f;
        if (current == null || current.clips == null || current.clips.Length == 0) return;

        stateVolume = current.volume;

        if (state == EnemyState.Attack)
        {
            PlayDetached(Pick(current), current.volume * DistanceVolume());
            return;
        }

        PlayRandom(current, current.loop);
        repeatTimer = current.repeatEvery;
    }

    void PlayRandom(StateSound s, bool loop)
    {
        var clip = Pick(s);
        if (clip == null) return;
        source.clip = clip;
        source.loop = loop;
        source.pitch = 1f + UnityEngine.Random.Range(-pitchVariation, pitchVariation);
        source.Play();
    }

    static AudioClip Pick(StateSound s) =>
        s.clips[UnityEngine.Random.Range(0, s.clips.Length)];

    float DistanceVolume()
    {
        if (enemy.player == null) return 1f;
        float d = Vector2.Distance(transform.position, enemy.player.transform.position);
        if (d <= fullVolumeDistance) return 1f;
        if (d >= hearingDistance) return 0f;
        return 1f - (d - fullVolumeDistance) / (hearingDistance - fullVolumeDistance);
    }

    static void PlayDetached(AudioClip clip, float volume)
    {
        if (clip == null) return;
        var go = new GameObject("Enemy Sound (one-shot)");
        var a = go.AddComponent<AudioSource>();
        a.spatialBlend = 0f;
        a.clip = clip;
        a.volume = volume;
        a.Play();
        Destroy(go, clip.length + 0.1f);
    }
}