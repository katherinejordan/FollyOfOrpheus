using UnityEngine;
using UnityEngine.InputSystem;

public class ControlsScreen : MonoBehaviour
{
    [SerializeField] private GameObject controlsPanel;
    [SerializeField] private InputReader reader;

    private bool waitingForClick;

    private void Start()
    {
        if (controlsPanel == null) return;
        controlsPanel.SetActive(true);
        Time.timeScale = 0f;
        reader.DisablePlayerActions();
        waitingForClick = true;
    }

    private void Update()
    {
        if (waitingForClick && WasStartPressed()) StartGame();
    }

    private static bool WasStartPressed()
    {
        bool clicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        bool gamepadPressed = Gamepad.current != null &&
            (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame);
        return clicked || gamepadPressed;
    }

    private void StartGame()
    {
        waitingForClick = false;
        controlsPanel.SetActive(false);
        Time.timeScale = 1f;
        reader.EnablePlayerActions();
    }
}
