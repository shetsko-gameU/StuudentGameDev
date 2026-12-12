using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class WaveProgressBarUI : MonoBehaviour
{
    public static WaveProgressBarUI Instance { get; private set; }
    public Slider slider;
    public TextMeshProUGUI waveText;
    private EnemyManager[] allManagers;
    private int totalEnemiesInLevel;
    private int lastCompletedWaves = -1;
    int totalEnemiesDefeated = 0;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Instance = this;
        // Automatically find all EnemyManagers in the current level
        allManagers = FindObjectsByType<EnemyManager>(FindObjectsSortMode.None);

        // Sum up the total number of enemies across all rooms
        totalEnemiesInLevel = 0;
        foreach (EnemyManager manager in allManagers)
        {
            if (manager.EnemiesPerWave != null)
            {
                for (int i = 0; i < manager.EnemiesPerWave.Count; i++)
                {
                    totalEnemiesInLevel += manager.EnemiesPerWave[i];
                }
            }
        }

        // Initialize the bar at 0%
        SetWaveProgress();
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    void SetWaveProgress()
    {

        float progressPercent = totalEnemiesInLevel > 0 ? (float)totalEnemiesDefeated / totalEnemiesInLevel : 0;
        slider.value = progressPercent;
        waveText.text = $"{Mathf.RoundToInt(progressPercent * 100)}%";
    }
    public void UpdateWaveProgress()
    {
        totalEnemiesDefeated += 1;
        SetWaveProgress();
    }
}
