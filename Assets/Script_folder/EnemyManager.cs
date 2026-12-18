using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Per-room enemy wave spawner. Sits inactive (Active = false) until the player enters its
/// trigger collider, then spawns from EnemyTypes at random SpawnLocations, waiting
/// EnemiesPerWave[wave] kills before advancing to the next wave. Fires OnCombatStarted the
/// moment the room is triggered and OnAllWavesCleared once the last wave is empty - other
/// systems (RoomExit, RoomMusicTrigger) react to those events without EnemyManager needing
/// to know what they do.
///
/// Setup:
///   1. Place a trigger-collider GameObject in the room; add this component.
///   2. Assign EnemyTypes (prefabs with an EnemyBase component), SpawnLocations (empty
///      Transforms in the room), and EnemiesPerWave (one int per wave).
///   3. Set SpawnTimerMax to control the delay between spawns within a wave.
///   4. Leave PlayerStats empty - it auto-finds the "Player"-tagged GameObject's
///      StatsManager on Awake, used to hand each spawned enemy a reference for damage calc.
/// </summary>
public class EnemyManager : MonoBehaviour
{
    public List <GameObject> SpawnLocations = new List<GameObject>();
    public List <GameObject> TempSpawnLocations = new List<GameObject>();
    public List<EnemyBase> EnemiesInWave = new List<EnemyBase>();
    public StatsManager PlayerStats;
    

    [Tooltip("Pool of enemy prefabs this manager can spawn. Each spawn picks one at random, " +
             "the same way a random SpawnLocation is picked.")]
    public GameObject[] EnemyTypes;
    public float SpawnTimer;
    public float SpawnTimerMax;

    public List<int> EnemiesPerWave;

    public bool Active;
    public int EnemyWave;
    public int EnemyWaveMax;

    /// <summary>Fires once, the moment the last configured wave has no enemies left. Lets
    /// other systems (e.g. RoomExit) react without EnemyManager needing to know what they do.</summary>
    public event System.Action OnAllWavesCleared;

    /// <summary>Fires once, the moment the player first triggers this room (Active flips false → true).
    /// Lets other systems (e.g. RoomMusicTrigger) react without EnemyManager needing to know what they do.</summary>
    public event System.Action OnCombatStarted;

    private bool allWavesCleared;

    private void Awake()
    {
        if (PlayerStats == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
                PlayerStats = player.GetComponent<StatsManager>();
        }

        if (PlayerStats == null)
            Debug.LogError($"EnemyManager on '{name}': No PlayerStats found — tag the Player \"Player\" (with a StatsManager on it) or assign PlayerStats manually.");

        if (EnemyTypes == null || EnemyTypes.Length == 0)
            Debug.LogError($"EnemyManager on '{name}': No EnemyTypes assigned.");

        if (SpawnLocations == null || SpawnLocations.Count == 0)
            Debug.LogError($"EnemyManager on '{name}': No SpawnLocations assigned.");

        if (EnemiesPerWave == null || EnemiesPerWave.Count == 0)
            Debug.LogError($"EnemyManager on '{name}': EnemiesPerWave is empty — no waves configured.");
        foreach (GameObject Location in SpawnLocations)
        {
            TempSpawnLocations.Add(Location);
        }
        // Hides the room-trigger volume's debug mesh in play mode. Guarded because the trigger
        // volume does not need a MeshRenderer to work, and an unguarded GetComponent here threw
        // in Awake and took the whole spawner down with it.
        MeshRenderer triggerVolumeMesh = GetComponent<MeshRenderer>();
        if (triggerVolumeMesh != null)
            triggerVolumeMesh.enabled = false;
    }

    // Update is called once per frame
    private void Update()
    {
        if (!Active) return;
        if (allWavesCleared) return;


        if (EnemyTypes == null || EnemyTypes.Length == 0 || SpawnLocations == null || SpawnLocations.Count == 0 || EnemiesPerWave == null)
            return;

        if (EnemyWave >= EnemiesPerWave.Count && allWavesCleared == false)
        {
            allWavesCleared = true;
            Debug.Log($"EnemyManager on '{name}': All waves cleared.");
            OnAllWavesCleared?.Invoke();
            return;
        }

        SpawnTimer -= Time.deltaTime;
        if (SpawnTimer <= 0)
        {
            if (EnemiesPerWave[EnemyWave] > 0)
            {
                SpawnEnemy();
                EnemiesPerWave[EnemyWave] -= 1;
                SpawnTimer = SpawnTimerMax;
            }
        }

        if (EnemiesPerWave[EnemyWave] <= 0 && EnemiesInWave.Count == 0)
        {
            EnemyWave += 1;
            TempSpawnLocations.Clear();
            foreach (GameObject Location in SpawnLocations)
            {
                TempSpawnLocations.Add(Location);
            }
        }
    }

    private void SpawnEnemy()
    {
        GameObject enemyPrefab = EnemyTypes[Random.Range(0, EnemyTypes.Length)];
        int RandomPostion = Random.Range(0, TempSpawnLocations.Count);
        Vector3 spawnPos = TempSpawnLocations[RandomPostion].transform.position;
        // Spawn puff, if this spawn point has one. Guarded so a spawn point without a
        // ParticleSystem child spawns silently instead of throwing mid-wave.
        ParticleSystem spawnEffect = TempSpawnLocations[RandomPostion].GetComponentInChildren<ParticleSystem>();
        if (spawnEffect != null)
            spawnEffect.Play();

        TempSpawnLocations.Remove(TempSpawnLocations[RandomPostion]);

        GameObject newEnemy = Instantiate(enemyPrefab, spawnPos, enemyPrefab.transform.rotation);

        EnemyBase enemyBase = newEnemy.GetComponent<EnemyBase>();
        if (enemyBase == null)
        {
            Debug.LogWarning($"EnemyManager on '{name}': Spawned '{enemyPrefab.name}' has no EnemyBase component — it won't be tracked and will block this wave from ever completing.");
            return;
        }

        EnemiesInWave.Add(enemyBase);

        if (enemyBase.stats != null)
            enemyBase.stats.OnDied += () => HandleEnemyDied(enemyBase);
        else
            Debug.LogWarning($"EnemyManager on '{name}': Spawned enemy '{newEnemy.name}' has no StatsManager assigned on its EnemyBase — it will never be removed from the wave when it dies.");
        enemyBase.Player_Stats = PlayerStats;
    }

    // Called when a tracked enemy's StatsManager fires OnDied. Without this, EnemiesInWave
    // never empties and EnemyWave can never advance past the first wave.
    //
    // Untracking only. This used to also Destroy the enemy immediately, which raced the
    // EnemyDeath state and won - so no wave-spawned enemy ever played its death animation.
    // EnemyDeath now owns destruction and schedules it for after the death clip. The wave
    // still advances the instant the enemy dies, because the wave cares about this list
    // rather than about whether the corpse has finished animating.
    private void HandleEnemyDied(EnemyBase enemyBase)
    {
        EnemiesInWave.Remove(enemyBase);
        WaveProgressBarUI.Instance.UpdateWaveProgress();
    }

    public void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.tag == "Player")
            ForceStart();
    }

    /// <summary>
    /// Starts the room the same way walking into the trigger does. Used by the potato
    /// performance harness so forest combat can be sampled without waiting on a walk-in.
    /// </summary>
    public void ForceStart()
    {
        if (!Active)
            OnCombatStarted?.Invoke();

        Active = true;
    }



}
