using TMPro;
using UnityEngine.UI;
using UnityEngine;

public class SelectBottle : MonoBehaviour
{
    private BottleController bottleController;

    private PipetController pipetController;

    private BeakerController beakerController;

    [SerializeField] private InputField amountInputField;
    [SerializeField] private Button suckButton;

    private void Awake()
    {
        bottleController = GetComponent<BottleController>();
        pipetController = FindAnyObjectByType<PipetController>();
        beakerController = FindAnyObjectByType<BeakerController>();
    }
    public void OnSuckButtonClicked()
    {
        string inputText = amountInputField.text.Trim();
        if (float.TryParse(inputText, out float amount))
        {
            if (amount > 0)
            {
                ExecuteSuckFromBottle(bottleController, amount);
            }
            else if (amount == 0)
            {
                ExecuteSuckFromBottle(bottleController, pipetController.defaultSuckAmount);
            }
        }
        else
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
        }
    }
    public void OnDispenseButtonClicked()
    {
        string inputText = amountInputField.text.Trim();
        if (float.TryParse(inputText, out float amount))
        {
            if (amount > 0)
            {
                ExecuteDispenseToBeaker(beakerController, amount);
            }
            else if (amount == 0)
            {
                ExecuteDispenseToBeaker(beakerController, pipetController.defaultSuckAmount);
            }
        }
        else
        {
            Debug.LogError("Dữ liệu nhập vào không phải là số hợp lệ!");
        }
    }

    /// <summary>
    /// Hàm điều phối rút dung dịch từ Bottle truyền sang Pipet
    /// </summary>
    private void ExecuteSuckFromBottle(BottleController bottle, float amount)
    {
        pipetController.SuckFromBottle(bottle, amount);

        Debug.Log($"Đã hút {amount}ml từ bình vào ống bơm.");

        amountInputField.text = "";
    }
    /// <summary>
    /// Hàm điều phối bơm dung dịch từ Pipet truyền sang Beaker
    /// </summary>
    private void ExecuteDispenseToBeaker(BeakerController beakerController, float amount)
    {
        pipetController.DispenseToBeaker(beakerController, amount);

        Debug.Log($"Đã bơm {amount}ml từ ống bơm vào bình pha chế.");

        amountInputField.text = "";
    }
}
