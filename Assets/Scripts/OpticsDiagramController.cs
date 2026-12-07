using UnityEngine;

[DisallowMultipleComponent]
public sealed class OpticsDiagramController : MonoBehaviour
{
    [SerializeField] private Camera diagramCamera;
    [SerializeField] private Material lineMaterial;
    [SerializeField, Range(0.5f, 60f)] private float objectDistanceCm = 5f;
    [SerializeField, Range(1f, 30f)] private float focalLengthCm = 10f;
    [SerializeField, Range(0.5f, 15f)] private float objectHeightCm = 3f;

    private const float CentimetresPerWorldUnit = 10f;
    private const int DashCount = 8;
    private static readonly Color AxisColor = new(0.59f, 0.65f, 0.72f);
    private static readonly Color LensColor = new(0.32f, 0.71f, 1f);
    private static readonly Color ObjectColor = new(0.27f, 0.92f, 0.66f);
    private static readonly Color ImageColor = new(0.93f, 0.57f, 1f);
    private static readonly Color RayColor = new(1f, 0.74f, 0.28f);

    private LineRenderer axis, lens, subject, image, leftFocus, rightFocus;
    private LineRenderer parallelRay, centralRay;
    private readonly LineRenderer[] parallelExtension = new LineRenderer[DashCount];
    private readonly LineRenderer[] centralExtension = new LineRenderer[DashCount];
    private Material generatedMaterial;
    private ThinLensModel.Result result;
    private bool imageInView;
    private bool dirty = true;
    private float lastAspect;

    private void Awake()
    {
        if (!diagramCamera)
            diagramCamera = Camera.main;
        if (!diagramCamera || !diagramCamera.orthographic)
        {
            Debug.LogError("OpticsDiagramController requires an orthographic camera.", this);
            enabled = false;
            return;
        }

        if (!lineMaterial)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader)
            {
                generatedMaterial = new Material(shader);
                lineMaterial = generatedMaterial;
            }
        }

        axis = CreateLine("OpticalLine", AxisColor, 0.012f);
        lens = CreateLine("Lens", LensColor, 0.028f);
        subject = CreateLine("Object", ObjectColor, 0.027f);
        image = CreateLine("Image", ImageColor, 0.027f);
        leftFocus = CreateLine("LeftFocus", LensColor, 0.022f);
        rightFocus = CreateLine("RightFocus", LensColor, 0.022f);
        parallelRay = CreateLine("ParallelRay", RayColor, 0.018f);
        centralRay = CreateLine("CentralRay", RayColor, 0.018f);
        for (int i = 0; i < DashCount; i++)
        {
            parallelExtension[i] = CreateLine($"ParallelExtension{i}", RayColor, 0.013f);
            centralExtension[i] = CreateLine($"CentralExtension{i}", RayColor, 0.013f);
        }

        // The scene root may be offset. Centre the existing camera on its diagram plane.
        diagramCamera.transform.SetPositionAndRotation(
            transform.TransformPoint(new Vector3(0f, 0f, -10f)), transform.rotation);
    }

    private void LateUpdate()
    {
        if (!dirty && Mathf.Approximately(lastAspect, diagramCamera.aspect))
            return;

        dirty = false;
        lastAspect = diagramCamera.aspect;
        Rebuild();
    }

    private void Rebuild()
    {
        result = ThinLensModel.Calculate(objectDistanceCm / 100f, focalLengthCm / 100f);

        float distance = objectDistanceCm / CentimetresPerWorldUnit;
        float focus = focalLengthCm / CentimetresPerWorldUnit;
        float height = objectHeightCm / CentimetresPerWorldUnit;
        float halfWidth = Mathf.Max(1.6f, distance * 1.15f, focus * 3.2f);
        float halfHeight = Mathf.Max(1.1f, height * 3.2f);
        diagramCamera.orthographicSize = Mathf.Max(halfHeight, halfWidth / lastAspect) * 1.15f;

        SetSegment(axis, new Vector2(-halfWidth, 0f), new Vector2(halfWidth, 0f));
        SetSegment(lens, new Vector2(0f, -height * 1.25f), new Vector2(0f, height * 1.25f));
        SetSegment(leftFocus, new Vector2(-focus, -0.06f), new Vector2(-focus, 0.06f));
        SetSegment(rightFocus, new Vector2(focus, -0.06f), new Vector2(focus, 0.06f));
        SetArrow(subject, -distance, height);

        Vector2 top = new(-distance, height);
        Vector2 lensTop = new(0f, height);
        float parallelSlope = -height / focus;
        float centralSlope = -height / distance;
        if (result.Kind == ThinLensModel.ImageKind.AtFocus)
            parallelSlope = centralSlope;

        SetRay(parallelRay, top, lensTop, parallelSlope, halfWidth, halfHeight);
        SetRay(centralRay, top, Vector2.zero, centralSlope, halfWidth, halfHeight);

        float imageX = result.ImageDistanceMetres.GetValueOrDefault() * 100f / CentimetresPerWorldUnit;
        float imageY = result.GetImageHeightMetres(objectHeightCm / 100f).GetValueOrDefault()
            * 100f / CentimetresPerWorldUnit;
        imageInView = result.ImageDistanceMetres.HasValue &&
            Mathf.Abs(imageX) <= halfWidth && Mathf.Abs(imageY) <= halfHeight;
        image.enabled = imageInView;
        if (imageInView)
            SetArrow(image, imageX, imageY);

        bool isVirtual = result.Kind == ThinLensModel.ImageKind.Virtual;
        if (isVirtual)
        {
            // Intersect the two lines independently of the position returned by the model.
            float intersectionX = height / (centralSlope - parallelSlope);
            SetExtension(parallelExtension, lensTop, parallelSlope, intersectionX, halfWidth, halfHeight);
            SetExtension(centralExtension, Vector2.zero, centralSlope, intersectionX, halfWidth, halfHeight);
        }
        else
        {
            HideExtension(parallelExtension);
            HideExtension(centralExtension);
        }
    }

    private void SetRay(LineRenderer line, Vector2 from, Vector2 atLens, float slope, float width, float height)
    {
        float exitX = Mathf.Min(width, (-height - atLens.y) / slope);
        line.positionCount = 3;
        line.SetPosition(0, transform.TransformPoint(from));
        line.SetPosition(1, transform.TransformPoint(atLens));
        line.SetPosition(2, transform.TransformPoint(new Vector2(exitX, atLens.y + slope * exitX)));
    }

    private void SetExtension(LineRenderer[] dashes, Vector2 start, float slope, float intersectionX, float width, float height)
    {
        float leftX = Mathf.Max(intersectionX, -width, (height - start.y) / slope);
        Vector2 end = new(leftX, start.y + slope * leftX);
        for (int i = 0; i < dashes.Length; i++)
        {
            dashes[i].enabled = true;
            SetSegment(dashes[i], Vector2.Lerp(start, end, (i + 0.25f) / DashCount),
                Vector2.Lerp(start, end, (i + 1f) / DashCount));
        }
    }

    private static void HideExtension(LineRenderer[] dashes)
    {
        foreach (LineRenderer dash in dashes)
            dash.enabled = false;
    }

    private LineRenderer CreateLine(string childName, Color color, float width)
    {
        Transform child = transform.Find(childName);
        if (!child)
        {
            child = new GameObject(childName).transform;
            child.SetParent(transform, false);
        }

        if (!child.TryGetComponent(out LineRenderer line))
            line = child.gameObject.AddComponent<LineRenderer>();
        if (lineMaterial)
            line.sharedMaterial = lineMaterial;
        line.useWorldSpace = true;
        line.loop = false;
        line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
        line.widthMultiplier = width;
        line.startColor = color;
        line.endColor = color;
        line.sortingOrder = childName.StartsWith("Parallel") || childName.StartsWith("Central") ? 1 : 2;
        return line;
    }

    private void SetSegment(LineRenderer line, Vector2 start, Vector2 end)
    {
        line.positionCount = 2;
        line.SetPosition(0, transform.TransformPoint(start));
        line.SetPosition(1, transform.TransformPoint(end));
    }

    private void SetArrow(LineRenderer line, float x, float height)
    {
        float head = Mathf.Min(Mathf.Abs(height) * 0.35f, 0.11f);
        float shoulder = height - Mathf.Sign(height) * head;
        line.positionCount = 5;
        line.SetPosition(0, transform.TransformPoint(new Vector2(x, 0f)));
        line.SetPosition(1, transform.TransformPoint(new Vector2(x, height)));
        line.SetPosition(2, transform.TransformPoint(new Vector2(x - head * 0.55f, shoulder)));
        line.SetPosition(3, transform.TransformPoint(new Vector2(x, height)));
        line.SetPosition(4, transform.TransformPoint(new Vector2(x + head * 0.55f, shoulder)));
    }

    private void OnGUI()
    {
        float focus = focalLengthCm / CentimetresPerWorldUnit;
        DrawAxisLabel(-focus, "F");
        DrawAxisLabel(0f, "O");
        DrawAxisLabel(focus, "F");

        GUILayout.BeginArea(new Rect(12f, 12f, Mathf.Min(365f, Screen.width - 24f), 250f), GUI.skin.box);
        bool previousChange = GUI.changed;
        GUI.changed = false;
        objectDistanceCm = DrawSlider("До предмета", objectDistanceCm, 0.5f, 60f);
        focalLengthCm = DrawSlider("Фокус", focalLengthCm, 1f, 30f);
        objectHeightCm = DrawSlider("Высота предмета", objectHeightCm, 0.5f, 15f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Внутри F")) objectDistanceCm = focalLengthCm * 0.5f;
        if (GUILayout.Button("В точке F")) objectDistanceCm = focalLengthCm;
        if (GUILayout.Button("За F")) objectDistanceCm = focalLengthCm * 1.5f;
        GUILayout.EndHorizontal();
        dirty |= GUI.changed;
        GUI.changed |= previousChange;

        if (result.ImageDistanceMetres.HasValue)
        {
            string kind = result.Kind == ThinLensModel.ImageKind.Virtual ? "Мнимое, прямое" : "Действительное, перевёрнутое";
            GUILayout.Label(kind);
            GUILayout.Label($"dᵢ = {result.ImageDistanceMetres * 100f:F1} см · M = {result.Magnification:F2}");
            if (!imageInView)
                GUILayout.Label("Изображение за пределами схемы");
        }
        else
        {
            GUILayout.Label(result.Kind == ThinLensModel.ImageKind.AtFocus
                ? "В фокусе: выходящие лучи параллельны"
                : "Проверь параметры линзы");
        }
        GUILayout.EndArea();
    }

    private void DrawAxisLabel(float x, string text)
    {
        Vector3 screenPoint = diagramCamera.WorldToScreenPoint(transform.TransformPoint(new Vector3(x, 0f, 0f)));
        GUI.Label(new Rect(screenPoint.x - 4f, Screen.height - screenPoint.y + 5f, 22f, 22f), text);
    }

    private static float DrawSlider(string label, float value, float min, float max)
    {
        GUILayout.Label($"{label} · {value:F1} см");
        return GUILayout.HorizontalSlider(value, min, max);
    }

    private void OnValidate()
    {
        dirty = true;
    }

    private void OnDestroy()
    {
        if (generatedMaterial)
            Destroy(generatedMaterial);
    }
}
