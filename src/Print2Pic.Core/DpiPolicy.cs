namespace Print2Pic.Core;

/// <summary>
/// Policy for the output image DPI: the value comes from the job print
/// ticket's PageResolution feature, but every path funnels through this
/// normalization so one place owns the accepted range and default.
/// </summary>
public static class DpiPolicy
{
    /// <summary>Default when the ticket carries no usable resolution.</summary>
    public const int Default = 300;

    /// <summary>Inclusive bounds of a resolution we are willing to render at.</summary>
    public const int Minimum = 72;
    public const int Maximum = 1200;

    /// <summary>
    /// Normalizes a raw DPI from the print ticket. Values inside the accepted
    /// range pass through; anything else (missing, 0, absurd) falls back to
    /// <see cref="Default"/>.
    /// </summary>
    public static int Normalize(int dpi)
        => dpi is >= Minimum and <= Maximum ? dpi : Default;
}
