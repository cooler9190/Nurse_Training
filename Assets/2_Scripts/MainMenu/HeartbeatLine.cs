using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The lifeline under the game title, drawn live over the title picture (which has no line of its own).
/// It draws itself from left to right, then rests dimly while a bright pulse runs along it now and then,
/// rising and falling with the beat. It is laid over the title picture and follows the picture's size.
/// </summary>
public class HeartbeatLine : VisualElement
{
    // The line as it was in the title picture, in picture pixels (1790 x 650)
    const float ImageWidth = 1790f;
    const float ImageHeight = 650f;
    const float LineThickness = 12f;
    static readonly Vector2[] Points =
    {
        new Vector2(700f, 487.5f),
        new Vector2(1088f, 487.5f),
        new Vector2(1130f, 417f),
        new Vector2(1186f, 521f),
        new Vector2(1228f, 487.5f),
        new Vector2(1775f, 487.5f)
    };

    static readonly Color LineColor = new Color(53f / 255f, 234f / 255f, 198f / 255f, 1f);
    const float DrawOnSeconds = 1.4f;
    const float RestAlpha = 0.45f;
    const float PulseSeconds = 1.7f;
    const float PauseSeconds = 1.3f;
    // How long the glowing tail is, as a share of the whole line
    const float PulseTail = 0.24f;

    static readonly float[] Lengths = BuildLengths();
    static readonly float Total = Lengths[Lengths.Length - 1];

    readonly Gradient coreGradient = BuildGradient(1f);
    readonly Gradient glowGradient = BuildGradient(0.22f);
    float startTime = -1f;

    public HeartbeatLine()
    {
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = 0f;
        style.top = 0f;
        style.right = 0f;
        style.bottom = 0f;
        generateVisualContent += Generate;
    }

    /// <summary>Starts the animation. Until then nothing is drawn.</summary>
    public void Begin()
    {
        if (startTime >= 0f)
        {
            return;
        }

        startTime = Time.realtimeSinceStartup;
        schedule.Execute(MarkDirtyRepaint).Every(16);
    }

    static float[] BuildLengths()
    {
        float[] lengths = new float[Points.Length];
        for (int i = 1; i < Points.Length; i++)
        {
            lengths[i] = lengths[i - 1] + Vector2.Distance(Points[i - 1], Points[i]);
        }

        return lengths;
    }

    // Fades in from nothing at the tail to full colour at the head
    static Gradient BuildGradient(float peakAlpha)
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(LineColor, 0f), new GradientColorKey(LineColor, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, 1f) });
        return gradient;
    }

    static Vector2 PointAt(float distance)
    {
        distance = Mathf.Clamp(distance, 0f, Total);
        for (int i = 1; i < Points.Length; i++)
        {
            if (distance <= Lengths[i])
            {
                float span = Lengths[i] - Lengths[i - 1];
                float along = span > 0f ? (distance - Lengths[i - 1]) / span : 0f;
                return Vector2.Lerp(Points[i - 1], Points[i], along);
            }
        }

        return Points[Points.Length - 1];
    }

    // Traces the line between two distances along it, mapped from picture pixels to this element
    static void Trace(Painter2D painter, float from, float to, float scale, Vector2 offset)
    {
        painter.BeginPath();
        painter.MoveTo(ToElement(PointAt(from), scale, offset));
        for (int i = 1; i < Points.Length - 1; i++)
        {
            if (Lengths[i] > from && Lengths[i] < to)
            {
                painter.LineTo(ToElement(Points[i], scale, offset));
            }
        }

        painter.LineTo(ToElement(PointAt(to), scale, offset));
    }

    static Vector2 ToElement(Vector2 point, float scale, Vector2 offset)
    {
        return offset + (point * scale);
    }

    void Generate(MeshGenerationContext context)
    {
        if (startTime < 0f)
        {
            return;
        }

        Rect rect = contentRect;
        if (rect.width < 1f || rect.height < 1f)
        {
            return;
        }

        // The picture is scaled to fit and centred, so the line follows it
        float scale = Mathf.Min(rect.width / ImageWidth, rect.height / ImageHeight);
        Vector2 offset = new Vector2((rect.width - (ImageWidth * scale)) * 0.5f, (rect.height - (ImageHeight * scale)) * 0.5f);
        float seconds = Time.realtimeSinceStartup - startTime;
        float tail = Total * PulseTail;

        // Draw-on first, then pulses with a pause between them
        float reached;
        float head;
        if (seconds < DrawOnSeconds)
        {
            float u = seconds / DrawOnSeconds;
            reached = Total * (1f - Mathf.Pow(1f - u, 3f));
            head = reached;
        }
        else
        {
            reached = Total;
            float phase = (seconds - DrawOnSeconds) % (PulseSeconds + PauseSeconds);
            head = phase < PulseSeconds ? (phase / PulseSeconds) * (Total + tail) : -1f;
        }

        Painter2D painter = context.painter2D;
        painter.lineJoin = LineJoin.Round;
        painter.lineCap = LineCap.Round;
        painter.lineWidth = LineThickness * scale;

        // The resting line
        if (reached > 0f)
        {
            Color rest = LineColor;
            rest.a = RestAlpha;
            painter.strokeColor = rest;
            Trace(painter, 0f, reached, scale, offset);
            painter.Stroke();
        }

        if (head <= 0f)
        {
            return;
        }

        // The pulse: a soft wide glow under a bright core, brightest at the head
        float from = Mathf.Max(0f, head - tail);
        float to = Mathf.Min(Total, head);
        if (to - from < 1f)
        {
            return;
        }

        painter.lineCap = LineCap.Butt;
        painter.lineWidth = LineThickness * scale * 2.6f;
        painter.strokeGradient = glowGradient;
        Trace(painter, from, to, scale, offset);
        painter.Stroke();

        painter.lineWidth = LineThickness * scale * 1.15f;
        painter.strokeGradient = coreGradient;
        Trace(painter, from, to, scale, offset);
        painter.Stroke();
    }
}
