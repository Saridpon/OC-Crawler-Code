
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class CombatClickHandler : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private LayerMask unitLayer;

    private CombatManager manager;
    private readonly System.Collections.Generic.List<RaycastResult> uiHits = new();

    private void Awake()
    {
        manager = FindFirstObjectByType<CombatManager>();
        if (mainCamera == null)
            mainCamera = Camera.main;
    }

    private void Update()
    {
        var pointer = Pointer.current;
        if (pointer == null || !pointer.press.wasPressedThisFrame) return;
        var position = pointer.position.ReadValue();
        var events = EventSystem.current;
        if (events)
        {
            events.RaycastAll(new PointerEventData(events) { position = position }, uiHits);
            foreach (var result in uiHits)
                if (result.module is UnityEngine.UI.GraphicRaycaster) return;
        }

        Ray ray = mainCamera.ScreenPointToRay(position);

        if (Physics.Raycast(
            ray,
            out RaycastHit hit,
            1000f,
            unitLayer))
        {
            CombatUnitView unit =
                hit.collider.GetComponentInParent<CombatUnitView>();

            if (unit != null)
            {
                unit.OnClicked();
                return;
            }
        }
        if (manager) manager.ReturnToActive();
    }
}
