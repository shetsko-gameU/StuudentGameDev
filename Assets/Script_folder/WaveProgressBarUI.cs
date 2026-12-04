using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class WaveProgressBarUI : MonoBehaviour
{
    public Slider slider;
    public TextMeshProUGUI waveText;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    void SetWaveProgress(float progressPercent)
    {
        slider.value = progressPercent;
        waveText.text = $"{Mathf.RoundToInt(progressPercent * 100)}%";
    }
}
