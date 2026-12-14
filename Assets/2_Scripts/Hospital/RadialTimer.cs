using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A ring that empties clockwise from the top as <see cref="Value"/> goes from 1 to 0. Sized to fill the band
/// between the white disc and the teal portrait disc of the time profile art. Its colour sweeps through the hues
/// as time runs out, cyan to green to yellow at half time, then orange to red, and under <see cref="LowValue"/> it
/// fades in and out with <see cref="Pulse"/>.
/// </summary>
[UxmlElement]
public partial class RadialTimer : VisualElement
{
    /// <summary>Below this the ring blinks.</summary>
    public const float LowValue = 0.2f;

    // Fractions of the element's size, measured on UI_TP_Back and UI_TP_Background
    const float RadiusFraction = 0.41f;
    const float WidthFraction = 0.12f;

    // Hues on the colour wheel, from 0 to 1
    const float FullHue = 0.5f;
    const float HalfHue = 1f / 6f;
    const float EmptyHue = 0f;

    float value = 1f;
    float pulse = 1f;

    [UxmlAttribute]
    public float Value
    {
        get => value;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (!Mathf.Approximately(clamped, this.value))
            {
                this.value = clamped;
                MarkDirtyRepaint();
            }
        }
    }

    /// <summary>0 to 1, how visible the ring is while it blinks.</summary>
    public float Pulse
    {
        get => pulse;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (!Mathf.Approximately(clamped, pulse))
            {
                pulse = clamped;
                if (this.value < LowValue)
                {
                    MarkDirtyRepaint();
                }
            }
        }
    }

    public RadialTimer()
    {
        pickingMode = PickingMode.Ignore;
        generateVisualContent += Draw;
    }

    void Draw(MeshGenerationContext context)
    {
        if (value <= 0f)
        {
            return;
        }

        Rect rect = contentRect;
        float size = Mathf.Min(rect.width, rect.height);
        if (size <= 0f)
        {
            return;
        }

        // Yellow lands on half time, so each half of the ring gets the same share of the colours
        float hue = value >= 0.5f
            ? Mathf.Lerp(HalfHue, FullHue, (value - 0.5f) * 2f)
            : Mathf.Lerp(EmptyHue, HalfHue, value * 2f);
        Color color = Color.HSVToRGB(hue, 1f, 1f);
        if (value < LowValue)
        {
            color.a = Mathf.Lerp(0.35f, 1f, pulse);
        }

        Painter2D painter = context.painter2D;
        painter.lineWidth = size * WidthFraction;
        painter.lineCap = LineCap.Butt;
        painter.strokeColor = color;
        painter.BeginPath();
        // A full circle drawn as 360 degrees can collapse to nothing, so it stops just short
        float sweep = Mathf.Min(value * 360f, 359.9f);
        painter.Arc(rect.center, size * RadiusFraction, Angle.Degrees(-90f), Angle.Degrees(-90f + sweep));
        painter.Stroke();
    }
}
