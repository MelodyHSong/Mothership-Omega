using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class ThemeDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = "bioluminescent-dusk";
    [JsonPropertyName("name")] public string Name { get; set; } = "Bioluminescent Dusk";
    [JsonPropertyName("version")] public string Version { get; set; } = "1.0";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("surfaces")] public ThemeSurfaces Surfaces { get; set; } = new();
    [JsonPropertyName("text")] public ThemeText Text { get; set; } = new();
    [JsonPropertyName("accents")] public ThemeAccents Accents { get; set; } = new();
    [JsonPropertyName("geometry")] public ThemeGeometry Geometry { get; set; } = new();
    [JsonPropertyName("typography")] public ThemeTypography Typography { get; set; } = new();
    [JsonPropertyName("motion")] public ThemeMotion Motion { get; set; } = new();
}

public sealed class ThemeSurfaces
{
    [JsonPropertyName("canvas")] public string Canvas { get; set; } = "#0E1418";
    [JsonPropertyName("panel")] public string Panel { get; set; } = "#151F26";
    [JsonPropertyName("panelElevated")] public string PanelElevated { get; set; } = "#1D2A33";
    [JsonPropertyName("borderSubtle")] public string BorderSubtle { get; set; } = "#2E4A52";
    [JsonPropertyName("hover")] public string Hover { get; set; } = "#233640";
}

public sealed class ThemeText
{
    [JsonPropertyName("primary")] public string Primary { get; set; } = "#E2F1EF";
    [JsonPropertyName("secondary")] public string Secondary { get; set; } = "#9CB8B5";
    [JsonPropertyName("muted")] public string Muted { get; set; } = "#678280";
}

public sealed class ThemeAccents
{
    [JsonPropertyName("primary")] public string Primary { get; set; } = "#5ED6C6";
    [JsonPropertyName("secondary")] public string Secondary { get; set; } = "#A79BFF";
    [JsonPropertyName("warmAlert")] public string WarmAlert { get; set; } = "#F2B866";
    [JsonPropertyName("destructive")] public string Destructive { get; set; } = "#F07F85";
    [JsonPropertyName("success")] public string Success { get; set; } = "#7FE09E";
}

public sealed class ThemeGeometry
{
    [JsonPropertyName("cornerRadiusPanel")] public double CornerRadiusPanel { get; set; } = 14;
    [JsonPropertyName("cornerRadiusControl")] public double CornerRadiusControl { get; set; } = 8;
    [JsonPropertyName("borderThickness")] public double BorderThickness { get; set; } = 1;
    [JsonPropertyName("glowOpacity")] public double GlowOpacity { get; set; } = 0.18;
}

public sealed class ThemeTypography
{
    [JsonPropertyName("uiFont")] public string UiFont { get; set; } = "Segoe UI Variable";
    [JsonPropertyName("monoFont")] public string MonoFont { get; set; } = "Cascadia Code";
}

public sealed class ThemeMotion
{
    [JsonPropertyName("ambientParticlesEnabled")] public bool AmbientParticlesEnabled { get; set; } = true;
    [JsonPropertyName("pauseAmbientWhenIdle")] public bool PauseAmbientWhenIdle { get; set; } = true;
    [JsonPropertyName("transitionMs")] public int TransitionMs { get; set; } = 180;
}
