using UnityEngine;

[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public sealed class SideCameraPreview : MonoBehaviour
{
    private Camera sideCamera;
    private RenderTexture previousTarget;
    private RenderTexture preview;

    private void OnEnable()
    {
        sideCamera = GetComponent<Camera>();
        previousTarget = sideCamera.targetTexture;
        preview = new RenderTexture(640, 360, 24)
        {
            name = "Side Camera Preview"
        };
        sideCamera.targetTexture = preview;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !preview)
            return;

        const float margin = 14f;
        float width = Mathf.Min(360f, Screen.width * 0.32f, Screen.height * 0.48f);
        float height = width * preview.height / preview.width;
        var rect = new Rect(Screen.width - width - margin, Screen.height - height - margin, width, height);
        GUI.Box(new Rect(rect.x - 3f, rect.y - 3f, rect.width + 6f, rect.height + 6f), GUIContent.none);
        GUI.DrawTexture(rect, preview, ScaleMode.ScaleToFit, false);
    }

    private void OnDisable()
    {
        if (sideCamera && sideCamera.targetTexture == preview)
            sideCamera.targetTexture = previousTarget;
        if (preview)
        {
            preview.Release();
            Destroy(preview);
        }
    }
}
