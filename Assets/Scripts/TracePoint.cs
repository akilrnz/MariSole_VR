using UnityEngine;

public class TracePoint : MonoBehaviour
{
    private bool completed = false;

    private void OnTriggerEnter(Collider other)
    {
        if (completed)
            return;

        if (!other.CompareTag("ChalkTip"))
            return;

        completed = true;

        Debug.Log(gameObject.name + " traced!");

        gameObject.SetActive(false);
    }
}