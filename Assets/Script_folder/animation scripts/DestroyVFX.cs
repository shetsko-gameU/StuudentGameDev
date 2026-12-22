using UnityEngine;
using UnityEngine.VFX;
public class DestroyVFX : MonoBehaviour
{

     private VisualEffect effect;
    public bool isStarted = false;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        effect = GetComponent<VisualEffect>();
    }

    // Update is called once per frame
    void Update()
    {
        if (effect.aliveParticleCount <= 0 && isStarted == true)
        {

           Destroy(gameObject);
        }
        Debug.Log(effect.aliveParticleCount);
        if (effect.aliveParticleCount > 0)
        {
            isStarted = true;
        }
    }
}
