using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MagnifierController))]
[DisallowMultipleComponent]
public sealed class MagnifierRayView : MonoBehaviour
{
    [SerializeField] private Renderer glass;
    [SerializeField] private Transform opticalCenter;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Shader glassShader;
    [SerializeField] private LayerMask visibleLayers = Physics.DefaultRaycastLayers;
    [SerializeField, Range(32, 192)] private int resolution = 96;
    [SerializeField, Range(1f, 60f)] private float refreshRate = 144f;
    [SerializeField, Min(0.1f)] private float range = 10f;

    private static readonly int LensImage = Shader.PropertyToID("_LensImage");
    private static readonly int LensRect = Shader.PropertyToID("_LensRect");
    private static readonly int LensHeight = Shader.PropertyToID("_LensHeight");
    private const float RayOffset = 0.0001f;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private readonly Dictionary<Texture2D, Texture2D> textureCopies = new();
    private readonly Dictionary<Collider, Surface> surfaces = new();
    private MagnifierController magnifier;
    private Material originalMaterial;
    private Material glassMaterial;
    private MeshCollider tableMeshCollider;
    private MeshCollider generatedTableCollider;
    private Texture2D image;
    private Color32[] pixels;
    private int imageSize;
    private float nextRefresh;

    private void Awake()
    {
        magnifier = GetComponent<MagnifierController>();
        if (!viewCamera)
            viewCamera = Camera.main;
        if (!opticalCenter)
            opticalCenter = transform.Find("OpticalCenter");
        if (!glass)
        {
            Transform glassChild = transform.Find("Lens");
            if (glassChild)
                glass = glassChild.GetComponent<Renderer>();
        }
        if (!glassShader)
            glassShader = Shader.Find("LensLab/Ray Traced Glass");

        if (!glass || !opticalCenter || !viewCamera || !glassShader)
        {
            Debug.LogError("MagnifierRayView requires the Lens renderer, OpticalCenter, camera and glass shader.", this);
            enabled = false;
            return;
        }

        imageSize = resolution;
        image = new Texture2D(imageSize, imageSize, TextureFormat.RGBA32, false, true)
        {
            name = "Magnifier ray image",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        pixels = new Color32[imageSize * imageSize];
        originalMaterial = glass.sharedMaterial;
        glassMaterial = new Material(glassShader);
        glassMaterial.SetTexture(LensImage, image);
        glass.sharedMaterial = glassMaterial;
        PrepareTableCollider();
    }

    private void PrepareTableCollider()
    {
        BoxCollider area = magnifier.TableArea;
        if (!area || !area.TryGetComponent(out MeshFilter meshFilter) || !meshFilter.sharedMesh)
            return;

        if (area.TryGetComponent(out MeshCollider existing) && existing.enabled &&
            !existing.isTrigger && !existing.convex && existing.sharedMesh == meshFilter.sharedMesh)
        {
            tableMeshCollider = existing;
            return;
        }

        generatedTableCollider = area.gameObject.AddComponent<MeshCollider>();
        generatedTableCollider.sharedMesh = meshFilter.sharedMesh;
        tableMeshCollider = generatedTableCollider;
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextRefresh)
            return;
        nextRefresh = Time.unscaledTime + 1f / refreshRate;

        Vector3 center = opticalCenter.position;
        Bounds bounds = glass.bounds;
        Vector3 min = bounds.min;
        Vector3 size = bounds.size;
        if (size.x <= 0f || size.z <= 0f)
            return;

        glassMaterial.SetVector(LensRect, new Vector4(min.x, min.z, size.x, size.z));
        glassMaterial.SetFloat(LensHeight, center.y);

        Vector3 viewDirection = viewCamera.transform.forward;
        Vector3 cameraPosition = viewCamera.transform.position;
        float focalLength = magnifier.FocalLengthMetres;
        bool orthographic = viewCamera.orthographic;
        for (int y = 0; y < imageSize; y++)
        {
            for (int x = 0; x < imageSize; x++)
            {
                var lensPoint = new Vector3(min.x + (x + 0.5f) * size.x / imageSize,
                    center.y, min.z + (y + 0.5f) * size.z / imageSize);
                Vector3 incoming = orthographic ? viewDirection : lensPoint - cameraPosition;
                pixels[y * imageSize + x] = Trace(lensPoint, incoming, center, focalLength);
            }
        }

        image.SetPixels32(pixels);
        image.Apply(false);
    }

    private Color32 Trace(Vector3 point, Vector3 incoming, Vector3 center, float focalLength)
    {
        // The lens stays horizontal. Use -Y as the forward optical axis.
        float axial = -incoming.y;
        if (axial <= 0.00001f || focalLength <= 0f)
            return default;

        Vector3 offset = point - center;
        var direction = new Vector3(incoming.x / axial - offset.x / focalLength,
            -1f, incoming.z / axial - offset.z / focalLength);
        direction.Normalize();

        Ray ray = new(point + direction * RayOffset, direction);
        int count = Physics.RaycastNonAlloc(ray, hits, range, visibleLayers, QueryTriggerInteraction.Ignore);
        RaycastHit[] candidates = hits;
        if (count == hits.Length)
        {
            candidates = Physics.RaycastAll(ray, range, visibleLayers, QueryTriggerInteraction.Ignore);
            count = candidates.Length;
        }

        float nearest = float.PositiveInfinity;
        RaycastHit closest = default;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = candidates[i];
            if (hit.distance >= nearest || hit.collider.transform.IsChildOf(transform))
                continue;
            // The movement bounds can be above the tabletop and do not have texture coordinates.
            if (hit.collider == magnifier.TableArea && tableMeshCollider && tableMeshCollider.enabled)
                continue;
            Surface surface = GetSurface(hit.collider);
            if (!surface.Renderer || !surface.Renderer.enabled)
                continue;
            closest = hit;
            nearest = hit.distance;
        }

        return closest.collider ? Sample(closest, GetSurface(closest.collider)) : default;
    }

    private Surface GetSurface(Collider collider)
    {
        if (surfaces.TryGetValue(collider, out Surface surface))
            return surface;

        Renderer renderer = collider.GetComponent<Renderer>();
        surface = new Surface(renderer, renderer ? renderer.sharedMaterials : null);
        surfaces.Add(collider, surface);
        return surface;
    }

    private Color Sample(RaycastHit hit, Surface surface)
    {
        if (surface.Materials.Length == 0)
            return Color.gray;

        MeshCollider meshCollider = hit.collider as MeshCollider;
        int materialIndex = 0;
        if (meshCollider && meshCollider.sharedMesh && hit.triangleIndex >= 0)
        {
            Mesh mesh = meshCollider.sharedMesh;
            int triangle = hit.triangleIndex;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                int triangles = (int)mesh.GetIndexCount(i) / 3;
                if (triangle < triangles)
                {
                    materialIndex = Mathf.Min(i, surface.Materials.Length - 1);
                    break;
                }
                triangle -= triangles;
            }
        }

        Material material = surface.Materials[materialIndex];
        if (!material)
            return Color.gray;
        string mapProperty = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        string tintProperty = material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
        Color color = material.HasProperty(tintProperty) ? material.GetColor(tintProperty) : Color.white;

        if (meshCollider && hit.triangleIndex >= 0 && material.HasProperty(mapProperty)
            && material.GetTexture(mapProperty) is Texture2D texture)
        {
            Vector2 uv = Vector2.Scale(hit.textureCoord, material.GetTextureScale(mapProperty))
                + material.GetTextureOffset(mapProperty);
            color *= GetTextureCopy(texture).GetPixelBilinear(uv.x, uv.y);
        }

        color.a = 1f;
        return color;
    }

    private Texture2D GetTextureCopy(Texture2D source)
    {
        if (textureCopies.TryGetValue(source, out Texture2D copy))
            return copy;

        // Copy the base map once so imported assets do not need Read/Write Enabled.
        int width = Mathf.Min(source.width, 2048);
        int height = Mathf.Min(source.height, 2048);
        RenderTexture previous = RenderTexture.active;
        RenderTexture temporary = RenderTexture.GetTemporary(width, height, 0,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        try
        {
            Graphics.Blit(source, temporary);
            RenderTexture.active = temporary;
            copy = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                wrapModeU = source.wrapModeU,
                wrapModeV = source.wrapModeV
            };
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            textureCopies.Add(source, copy);
            return copy;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temporary);
        }
    }

    private void OnDestroy()
    {
        if (glass && glass.sharedMaterial == glassMaterial)
            glass.sharedMaterial = originalMaterial;
        Destroy(glassMaterial);
        Destroy(image);
        if (generatedTableCollider)
            Destroy(generatedTableCollider);
        foreach (Texture2D texture in textureCopies.Values)
            Destroy(texture);
    }

    private readonly struct Surface
    {
        public readonly Renderer Renderer;
        public readonly Material[] Materials;

        public Surface(Renderer renderer, Material[] materials)
        {
            Renderer = renderer;
            Materials = materials;
        }
    }
}
