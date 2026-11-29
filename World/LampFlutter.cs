using UnityEngine;

// The house's old wiring (27/11, Gustavo: "tudo no jogo parece muito estático"): now and then one fitting near the
// player dips and stutters for a moment, then holds again. One lamp at a time, picked among the lit ones within
// `radius` of the camera, so it is seen; nothing runs per lamp. How often: GameTuning.lampFlutterEvery (0 = never).
// Put on the parent of the fittings' lights (ManorLamps).
public sealed class LampFlutter : MonoBehaviour
{
    [SerializeField]
    private float radius = 14f;

    private TunedLamp[] lamps;
    private Transform viewer;
    private TunedLamp current;
    private float until;
    private float next;
    private float seed;

    private void Start()
    {
        lamps = GetComponentsInChildren<TunedLamp>(true);
        Schedule();
    }

    private void Schedule()
    {
        float every = GameTuning.Instance.lampFlutterEvery;
        next = every <= 0f ? float.PositiveInfinity : Time.time + Random.Range(0.5f, 1.5f) * every;
    }

    private void Update()
    {
        if (current != null)
        {
            if (Time.time >= until)
            {
                current.SetFlutter(1f);
                current = null;
                Schedule();
                return;
            }

            // A stutter, not a pulse: noise pushed towards its ends, so the lamp is mostly on or mostly out.
            float n = Mathf.PerlinNoise(seed, Time.time * 17f);
            current.SetFlutter(Mathf.Lerp(0.12f, 1f, Mathf.SmoothStep(0.25f, 0.6f, n)));
            return;
        }

        if (Time.time < next)
        {
            return;
        }

        if (GameTuning.Instance.lampFlutterEvery <= 0f || lamps == null || lamps.Length == 0)
        {
            Schedule();
            return;
        }

        if (viewer == null)
        {
            Camera main = Camera.main;
            if (main == null)
            {
                Schedule();
                return;
            }

            viewer = main.transform;
        }

        // A few tries at random: a lit lamp near the viewer, or none this time.
        for (int i = 0; i < 8; i++)
        {
            TunedLamp lamp = lamps[Random.Range(0, lamps.Length)];
            if (lamp == null || !lamp.isActiveAndEnabled || lamp.IsBounce)
            {
                continue;
            }

            Light light = lamp.GetComponent<Light>();
            if (!light.enabled || light.intensity <= 0.01f || (lamp.transform.position - viewer.position).sqrMagnitude > radius * radius)
            {
                continue;
            }

            current = lamp;
            seed = Random.value * 100f;
            until = Time.time + Random.Range(0.35f, 1.3f);
            return;
        }

        Schedule();
    }

    private void OnDisable()
    {
        if (current != null)
        {
            current.SetFlutter(1f);
            current = null;
        }
    }
}
