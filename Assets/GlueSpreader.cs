using UnityEngine;

public class GlueSpreader : MonoBehaviour
{
    [Header("Brush Visuals & Prefab")]
    public GameObject wetTip;           
    public GameObject rugbyPatchPrefab; 

    [Header("Gluing Settings")]
    public bool hasGlue = false;
    public int maxSpreads = 5;          
    private int currentSpreads = 0;

    [Header("Cooldown / Anti-Spam")]
    public float spreadCooldown = 0.3f; // Oras bago makapag-pahid uli ng panibagong patch
    private float nextSpreadTime = 0f;

    private void OnTriggerEnter(Collider other)
    {
        // 1. SAW SAW MECHANIC: Kapag pumasok sa Jar Trigger
        if (other.CompareTag("GlueJar"))
        {
            hasGlue = true;
            currentSpreads = maxSpreads;

            if (wetTip != null) 
                wetTip.SetActive(true); 

            Debug.Log("Nabasang muli ng Rugby ang brush!");
        }

        // 2. PAHID MECHANIC: Kapag tumama sa Plane / Leather
        if (hasGlue && other.CompareTag("Leather") && Time.time >= nextSpreadTime)
        {
            if (rugbyPatchPrefab != null)
            {
                // Mag-i-spawn sa dulo ng brush, nakatapat sa plane
                Vector3 spawnPosition = transform.position;
                Quaternion spawnRotation = Quaternion.Euler(90f, 0f, 0f); 

                Instantiate(rugbyPatchPrefab, spawnPosition, spawnRotation, other.transform);
                Debug.Log("Nakapag-pahid ng Rugby Patch!");
            }

            nextSpreadTime = Time.time + spreadCooldown;
            currentSpreads--;

            // Kapag naubos na ang glue sa brush
            if (currentSpreads <= 0)
            {
                hasGlue = false;

                if (wetTip != null) 
                    wetTip.SetActive(false); 

                Debug.Log("Naubos na ang Rugby sa brush! Isawsaw ulit.");
            }
        }
    }
}