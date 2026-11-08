// Assets/Scripts/Lab/LabBottle.cs   (NEW)
using System.Collections;
using UnityEngine;

/// <summary>
/// One physical substance bottle on the items table. Pure data + the
/// return-home motion after you drop it. Picking/dragging/pouring is handled
/// by LabDragDrop via raycasts - this class stays dumb on purpose.
/// </summary>
public class LabBottle : MonoBehaviour
{
    public SubstanceData Substance { get; private set; }

    private Vector3 home;
    private bool returning;

    public void Init(SubstanceData substance)
    {
        Substance = substance;
        home = transform.position;
    }

    /// <summary>Fly the bottle back to its spot on the items table.</summary>
    public void ReturnHome()
    {
        if (!returning) StartCoroutine(GoHome());
    }

    private IEnumerator GoHome()
    {
        returning = true;
        Vector3 from = transform.position;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.18f)
        {
            transform.position = Vector3.Lerp(from, home, t);
            yield return null;
        }
        transform.position = home;
        returning = false;
    }
}