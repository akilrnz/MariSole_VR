using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

public class SetTurnTypeFromPlayerPref : MonoBehaviour
{
    public SnapTurnProvider snapTurn;
    public ContinuousTurnProvider continuousTurn;

    // Start is called before the first frame update
    void Start()
    {
        ApplyPlayerPref();
    }

public void ApplyPlayerPref()
    {
        bool useSnapTurn = PlayerPrefs.GetInt("turn", 0) == 0;

        if (snapTurn != null)
            snapTurn.enabled = useSnapTurn;

        if (continuousTurn != null)
            continuousTurn.enabled = !useSnapTurn;
    }
}
