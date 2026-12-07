using System;

public static class ThinLensModel
{
    private const float FocusToleranceMetres = 0.00001f;

    public enum ImageKind
    {
        InvalidInput,
        AtFocus,
        Virtual,
        Real
    }

    public readonly struct Result
    {
        public ImageKind Kind { get; }
        public float? ImageDistanceMetres { get; }
        public float? Magnification { get; }

        internal Result(ImageKind kind, float? imageDistanceMetres = null, float? magnification = null)
        {
            Kind = kind;
            ImageDistanceMetres = imageDistanceMetres;
            Magnification = magnification;
        }

        // A negative height places the top of the inverted image below the optical axis.
        public float? GetImageHeightMetres(float objectHeightMetres)
        {
            return Magnification * objectHeightMetres;
        }
    }

    public static Result Calculate(float objectDistanceMetres, float focalLengthMetres)
    {
        if (!float.IsFinite(objectDistanceMetres) || objectDistanceMetres <= 0f ||
            !float.IsFinite(focalLengthMetres) || focalLengthMetres <= 0f)
        {
            return new Result(ImageKind.InvalidInput);
        }

        float distanceFromFocus = objectDistanceMetres - focalLengthMetres;
        if (Math.Abs(distanceFromFocus) <= FocusToleranceMetres)
            return new Result(ImageKind.AtFocus);

        float magnification = -focalLengthMetres / distanceFromFocus;
        float imageDistance = -magnification * objectDistanceMetres;
        if (!float.IsFinite(imageDistance) || !float.IsFinite(magnification))
            return new Result(ImageKind.InvalidInput);

        ImageKind kind = distanceFromFocus < 0f ? ImageKind.Virtual : ImageKind.Real;
        return new Result(kind, imageDistance, magnification);
    }

    public static bool TryFindFocalLength(float objectDistanceMetres, float targetMagnification,
        out float focalLengthMetres)
    {
        focalLengthMetres = 0f;
        if (!float.IsFinite(objectDistanceMetres) || objectDistanceMetres <= 0f ||
            !float.IsFinite(targetMagnification) || targetMagnification <= 1f)
            return false;

        float focalLength = objectDistanceMetres + objectDistanceMetres / (targetMagnification - 1f);
        if (!float.IsFinite(focalLength) || focalLength - objectDistanceMetres <= FocusToleranceMetres)
            return false;

        focalLengthMetres = focalLength;
        return true;
    }
}
