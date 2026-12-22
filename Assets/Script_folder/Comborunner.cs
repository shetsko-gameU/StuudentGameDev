using System;
using System.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Replaces PlayerAttack. Add to the player alongside StatsManager.
///
/// How it works:
///   1. Player presses attack — OnAttack() is called from the Input System.
///   2. ComboRunner fires the current hit (animation + damage after hitCheckDelay).
///   3. A chain window opens — player has chainWindowSeconds to press again.
///   4. If they press in time → next hit fires, window resets.
///   5. If they don't press in time → combo resets to hit 0.
///   6. Input pressed during an active hit is buffered and fires as soon as the hit resolves.
///
/// Events you can subscribe to:
///   OnComboStarted          — first hit of a new combo began
///   OnHitLanded(int, float) — any hit landed (index, damage dealt)
///   OnComboFinished         — last hit of the combo landed
///   OnComboReset            — chain window expired without input
///
/// Checking first / last hit:
///   comboRunner.IsFirstHit  — true while the first hit is active
///   comboRunner.IsLastHit   — true while the last hit is active
/// </summary>
public class ComboRunner : MonoBehaviour
{
    // ------------------------------------------------------------------ Inspector

    [Header("References")]
    [Tooltip("The player's StatsManager. Auto-found if left empty.")]
    public StatsManager stats;

    [Tooltip("The AttackHitbox on the weapon/hand child object.")]
    public AttackHitbox hitbox;

    [Tooltip("The player's Animator.")]
    public Animator animator;

    [Header("Combo")]
    [Tooltip("The ComboSO asset that defines this combo's hits.")]
    public ComboSO combo;

    [Tooltip("If true: animation events on the face mesh control when the hitbox fires. " +
             "ComboRunner sets the damage but does NOT call FireHit. " +
             "If false: ComboRunner fires the hitbox itself after hitCheckDelay.")]
    public bool useAnimationEvents = false;

    // ------------------------------------------------------------------ Events

    /// <summary>Fires when the first hit of a new combo begins.</summary>
    public event Action OnComboStarted;

    /// <summary>Fires every time a hit actually lands. (hitIndex, damage)</summary>
    public event Action<int, float> OnHitLanded;

    /// <summary>Fires after the last hit of the combo lands.</summary>
    public event Action OnComboFinished;

    /// <summary>Fires when the chain window expires without input — combo dropped.</summary>
    public event Action OnComboReset;

    // ------------------------------------------------------------------ Properties

    /// <summary>True while the combo is on its first hit.</summary>
    public bool IsFirstHit => currentHitIndex == 0;

    /// <summary>True while the combo is on its last hit.</summary>
    public bool IsLastHit => combo != null && currentHitIndex == combo.hits.Length - 1;

    /// <summary>Which hit in the combo we are currently on (0 = first).</summary>
    public int CurrentHitIndex => currentHitIndex;

    /// <summary>
    /// True while a swing is resolving or the chain window is still open for the next input.
    /// Read by PlayerStateMachine to decide when the player is in the Attack state. Exposed
    /// read-only on purpose: ComboRunner stays the owner of its own sequencing, and the
    /// state machine only observes it.
    /// </summary>
    public bool IsAttacking => hitActive || inChainWindow;

    // ------------------------------------------------------------------ Runtime state

    private int currentHitIndex = 0;
    private float chainTimer = 0f;
    private bool inChainWindow = false;
    private bool hitActive = false;
    private bool attackBuffered = false;

    // ------------------------------------------------------------------ Lifecycle

    public GameObject swordSwingVFX;
    public GameObject swordSwingVFX2;
    public Transform VFXpos;
    public Transform VFXpos2;
    public float VFXscale;

    // ------------------------------------------------------------------ VFX
    private void Awake()
    {
        if (stats == null)
            stats = GetComponent<StatsManager>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (hitbox == null)
            hitbox = GetComponentInChildren<AttackHitbox>();

        if (stats == null)
            Debug.LogError($"ComboRunner on '{name}': No StatsManager found.");

        if (animator == null)
            Debug.LogError($"ComboRunner on '{name}': No Animator found — assign it in the Inspector or add an Animator component to this GameObject.");

        if (hitbox == null)
            Debug.LogError($"ComboRunner on '{name}': No AttackHitbox assigned.");

        if (combo == null)
            Debug.LogError($"ComboRunner on '{name}': No ComboSO assigned.");
    }

    private void Update()
    {
        // Count down the chain window
        if (inChainWindow)
        {
            chainTimer += Time.deltaTime;

            float windowDuration = combo.hits[currentHitIndex > 0 ? currentHitIndex - 1 : 0].chainWindowSeconds;

            if (chainTimer >= windowDuration)
            {
                Debug.Log("Timeout");
                // Player didn't press in time — reset the combo
                inChainWindow = false;
                currentHitIndex = 0;
                chainTimer = 0f;
                resetTriggers();
                OnComboReset?.Invoke();
#if COMBAT_DEBUG
                Debug.Log("ComboRunner: Chain window expired — combo reset.");
#endif
            }
        }

        // Fire buffered input as soon as the current hit resolves
        if (attackBuffered && !hitActive)
        {
            attackBuffered = false;
            TriggerCurrentHit();
        }
    }

    // ------------------------------------------------------------------ Input

    /// <summary>
    /// Wire this to the Attack action in the Input System (same as OnAttack on PlayerAttack).
    /// </summary>
    public void OnAttack(InputAction.CallbackContext context)
    {
        if (!context.performed) return;
        if (stats != null && stats.IsDead) return;

        if (!hitActive)
        {
            TriggerCurrentHit();
        }
        else
        {
            // Hit is still active — buffer it so it fires as soon as possible
            attackBuffered = true;
        }
    }

    // ------------------------------------------------------------------ Core logic

    private void TriggerCurrentHit()
    {
        if (combo == null || combo.hits == null || combo.hits.Length == 0) return;

        ComboHitData hitData = combo.hits[currentHitIndex];
        bool isFirst = IsFirstHit;
        bool isLast = IsLastHit;
        int hitIndex = currentHitIndex;
        float damage = stats != null

            ? stats.Attack * hitData.damageMultiplier
            : hitData.damageMultiplier;

        // Tell the hitbox what damage to deal before the animation fires.
        // This way when AnimationEventRelay calls EnableHitbox the damage is already set.
        // SetHitContext must happen here too — currentHitIndex advances a few lines below,
        // so isFirst/isLast have to be captured now, not read live when the hit resolves.
        if (hitbox != null)
        {
            hitbox.SetDamage(damage);
            hitbox.SetHitContext(isFirst, isLast);
        }

        // Fire animation trigger
        if (animator != null && !string.IsNullOrEmpty(hitData.animatorTrigger))
            animator.SetTrigger(hitData.animatorTrigger);

        // Fire combo started event on the first hit.
        // Guard: skip OnComboStarted for single-hit combos (where isFirst and isLast are
        // both true) so listeners don't see both "combo started" and "combo finished" fire
        // for the same swing.
        if (isFirst && !isLast)
        {
            OnComboStarted?.Invoke();
#if COMBAT_DEBUG
            Debug.Log($"ComboRunner: Combo started — '{hitData.displayName}'");
#endif
        }

        // Advance or reset the combo index
        if (isLast)
        {
            currentHitIndex = 0;
            inChainWindow = false;
            chainTimer = 0f;
        }
        else
        {
            currentHitIndex++;
            inChainWindow = true;
            chainTimer = 0f;
        }
        GameObject newSwing = Instantiate(swordSwingVFX);
        newSwing.transform.position = VFXpos.position;
        newSwing.transform.rotation = VFXpos.rotation;
        if (currentHitIndex == 2)
        {
            newSwing.transform.position = VFXpos2.position;
            newSwing.transform.rotation = VFXpos2.rotation;
            //newSwing.transform.localRotation *= Quaternion.Euler(0, 0, 160);
        }
        
        newSwing.transform.localScale = Vector3.one * VFXscale;
        if (currentHitIndex == 2)
        {
            newSwing.transform.SetParent(VFXpos2);
        }
        if (currentHitIndex == 1) 
        {
            newSwing.transform.SetParent(VFXpos);
        }
        // Fire the hit after the delay — this is where damage is dealt
        StartCoroutine(ResolveHit(hitData, hitIndex, damage, isFirst, isLast));
    }

    private IEnumerator ResolveHit(ComboHitData hitData, int hitIndex, float damage, bool isFirst, bool isLast)
    {
        hitActive = true;
        //hitData.hitCheckDelay = animator.GetCurrentAnimatorClipInfo(0)[0].clip.length / animator.GetCurrentAnimatorStateInfo(0).speed;
        //Debug.Log(hitData.hitCheckDelay);
        // Wait for the hit check delay (sync with swing animation)
        if (hitData.hitCheckDelay > 0f)
            yield return new WaitForSeconds(hitData.hitCheckDelay);

        // Deal damage via the hitbox — only if not using animation events.
        // When useAnimationEvents is true the AnimationEventRelay handles
        // enabling the hitbox at the right frame. Damage is already set
        // via SetDamage() above so OnTriggerEnter will use the correct value.
        if (!useAnimationEvents && hitbox != null)
            hitbox.FireHit(damage);

        // Fire events
        OnHitLanded?.Invoke(hitIndex, damage);

        if (isLast)
        {
            resetTriggers();
            OnComboFinished?.Invoke();
#if COMBAT_DEBUG
            Debug.Log($"ComboRunner: Combo finished — last hit '{hitData.displayName}' dealt {damage} damage.");
#endif
        }
#if COMBAT_DEBUG
        else
        {
            Debug.Log($"ComboRunner: Hit {hitIndex} '{hitData.displayName}' dealt {damage} damage.");
        }
#endif

        hitActive = false;
    }
    public void resetTriggers()
    {
        foreach(ComboHitData comboHit in combo.hits)
        {
            animator.ResetTrigger(comboHit.animatorTrigger);
        }

        

    }
}