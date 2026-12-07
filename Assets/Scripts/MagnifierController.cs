using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class MagnifierController : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Collider pickupCollider;
    [SerializeField] private Transform opticalCenter;
    [SerializeField] private Transform paperSurface;
    [SerializeField] private BoxCollider tableArea;

    [Header("Height above the paper (metres)")]
    [SerializeField, Min(0.001f)] private float minimumHeight = 0.04f;
    [FormerlySerializedAs("pickupHeight")]
    [SerializeField, Min(0.001f)] private float initialHeight = 0.04f;
    [SerializeField, Min(0.001f)] private float maximumHeight = 0.20f;
    [SerializeField, Min(0.001f)] private float scrollStep = 0.001f;

    [Header("Optics (metres)")]
    [SerializeField, Min(0.001f)] private float focalLengthMetres = 0.10f;

    private bool isDragging;
    private Vector3 grabOffset;
    private Vector2 tablePadding;
    private string magnificationInput = "3";
    private string focusMessage;

    public float ObjectDistanceMetres => opticalCenter.position.y - paperSurface.position.y;
    public float FocalLengthMetres => focalLengthMetres;
    internal BoxCollider TableArea => tableArea;

    private void Awake()
    {
        if (!viewCamera)
            viewCamera = Camera.main;

        if (!viewCamera || !pickupCollider || !opticalCenter || !paperSurface || !tableArea)
        {
            Debug.LogError("MagnifierController requires a camera, pickup collider, optical center, paper surface, and table area.", this);
            enabled = false;
            return;
        }

        Bounds pickupBounds = pickupCollider.bounds;
        Vector3 offset = pickupBounds.center - opticalCenter.position;
        tablePadding = new Vector2(
            pickupBounds.extents.x + Mathf.Abs(offset.x),
            pickupBounds.extents.z + Mathf.Abs(offset.z));
        Vector3 start = opticalCenter.position;
        start.y = paperSurface.position.y + initialHeight;
        SetCenter(start);
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.isPressed)
        {
            isDragging = false;
            return;
        }

        Vector2 cursor = mouse.position.ReadValue();
        if (!viewCamera.pixelRect.Contains(cursor))
            return;

        Ray ray = viewCamera.ScreenPointToRay(cursor);
        if (!isDragging)
        {
            Vector2 guiCursor = new Vector2(cursor.x, Screen.height - cursor.y);
            if (!mouse.leftButton.wasPressedThisFrame || FocusPanelRect.Contains(guiCursor))
                return;

            Physics.SyncTransforms();
            if (!pickupCollider.Raycast(ray, out _, Mathf.Infinity) ||
                !TryPointAtHeight(ray, opticalCenter.position.y, out Vector3 cursorPoint))
                return;

            grabOffset = opticalCenter.position - cursorPoint;
            grabOffset.y = 0f;
            isDragging = true;
        }

        float height = ObjectDistanceMetres;
        float scrollY = mouse.scroll.ReadValue().y;
        if (scrollY != 0f)
            height = Mathf.Clamp(height + Mathf.Sign(scrollY) * scrollStep, minimumHeight, maximumHeight);
        if (TryPointAtHeight(ray, paperSurface.position.y + height, out Vector3 point))
            SetCenter(point + grabOffset);
    }

    private static bool TryPointAtHeight(Ray ray, float centerY, out Vector3 point)
    {
        Plane movementPlane = new Plane(Vector3.up, new Vector3(0f, centerY, 0f));
        bool hit = movementPlane.Raycast(ray, out float distance);
        point = ray.GetPoint(distance);
        return hit;
    }

    private void SetCenter(Vector3 center)
    {
        Bounds bounds = tableArea.bounds;
        float paddingX = Mathf.Min(tablePadding.x, bounds.extents.x);
        float paddingZ = Mathf.Min(tablePadding.y, bounds.extents.z);
        center.x = Mathf.Clamp(center.x, bounds.min.x + paddingX, bounds.max.x - paddingX);
        center.z = Mathf.Clamp(center.z, bounds.min.z + paddingZ, bounds.max.z - paddingZ);
        transform.position += center - opticalCenter.position;
    }

    private void OnGUI()
    {
        float objectDistance = ObjectDistanceMetres;
        ThinLensModel.Result image = ThinLensModel.Calculate(objectDistance, focalLengthMetres);
        string imageText = image.Kind switch
        {
            ThinLensModel.ImageKind.Virtual => $"Мнимое изображение · dᵢ = {image.ImageDistanceMetres * 100f:F1} см · M = {image.Magnification:+0.00;-0.00;0.00}",
            ThinLensModel.ImageKind.Real => $"Действительное изображение · dᵢ = {image.ImageDistanceMetres * 100f:F1} см · M = {image.Magnification:+0.00;-0.00;0.00}",
            ThinLensModel.ImageKind.AtFocus => "В фокусе: изображение на конечном расстоянии не образуется",
            _ => "Укажите положительные расстояние до листа и фокус"
        };

        bool isReal = image.Kind == ThinLensModel.ImageKind.Real;
        GUI.Box(new Rect(12f, 12f, 430f, isReal ? 105f : 82f), GUIContent.none);
        GUI.Label(new Rect(22f, 18f, 410f, 22f), $"До листа: {objectDistance * 100f:F1} см · Фокус: {focalLengthMetres * 100f:F1} см");
        GUI.Label(new Rect(22f, 41f, 410f, 22f), imageText);
        if (isReal)
        {
            float cameraDistance = viewCamera.transform.position.y - opticalCenter.position.y;
            string note = cameraDistance < image.ImageDistanceMetres.GetValueOrDefault()
                ? "Камера перед плоскостью перевёрнутого изображения"
                : "Переворот относится к изображению в плоскости dᵢ";
            GUI.Label(new Rect(22f, 64f, 410f, 22f), note);
        }
        GUI.Label(new Rect(22f, isReal ? 87f : 64f, 410f, 22f), "Удерживай ЛКМ на лупе ; колёсико меняет высоту");
        DrawFocusPanel();
    }

    private static Rect FocusPanelRect => new Rect(Mathf.Max(12f, Screen.width - 252f), Screen.width < 700 ? 123f : 12f, 240f, 112f);

    private void DrawFocusPanel()
    {
        Rect panel = FocusPanelRect;
        GUI.Box(panel, "Подбор фокуса");
        GUI.Label(new Rect(panel.x + 10f, panel.y + 26f, 100f, 22f), "Желаемое M");
        magnificationInput = GUI.TextField(new Rect(panel.x + 110f, panel.y + 26f, 120f, 22f), magnificationInput, 16);
        if (GUI.Button(new Rect(panel.x + 10f, panel.y + 53f, 220f, 24f), "Поменять фокус"))
            ApplyTargetMagnification();
        GUI.Label(new Rect(panel.x + 10f, panel.y + 80f, 220f, 22f), focusMessage ?? $"Фокус: {focalLengthMetres * 100f:F2} см");
    }

    private void ApplyTargetMagnification()
    {
        if (!float.TryParse(magnificationInput.Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out float target) || !float.IsFinite(target) || target <= 1f)
        {
            focusMessage = "Введите число больше 1";
            return;
        }

        if (!ThinLensModel.TryFindFocalLength(ObjectDistanceMetres, target, out float focus))
        {
            focusMessage = "Фокус для такого M не найден";
            return;
        }

        focalLengthMetres = focus;
        focusMessage = $"Новый фокус: {focus * 100f:F2} см";
    }

    private void OnValidate()
    {
        maximumHeight = Mathf.Max(minimumHeight, maximumHeight);
        initialHeight = Mathf.Clamp(initialHeight, minimumHeight, maximumHeight);
    }
}
