using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Tests that drive a process-wide ImGui context run alone: ImGui's current
/// context is one global, which <c>CreateContext</c> and <c>DestroyContext</c>
/// swap for a moment, so another test's context must not come and go
/// meanwhile. Every test class that creates an ImGui context in process joins
/// this collection (<c>[Collection(ImGuiContextCollection.Name)]</c>) and
/// makes its context with <see cref="HeadlessImGui"/>.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ImGuiContextCollection
{
    public const string Name = "In-process ImGui context";
}

/// <summary>
/// An ImGui context for drawing in process, with no window and no renderer:
/// <see cref="Create"/> makes it current with no <c>imgui.ini</c> and the
/// default font, and a display size, so <c>NewFrame</c> runs.
/// </summary>
internal static class HeadlessImGui
{
    /// <summary>
    /// Makes a context current, set up to draw headless, and returns it
    /// (destroy it with <c>ImGui.DestroyContext</c> in a <c>finally</c>).
    /// <c>IniFilename</c> and <c>AddFontDefault</c>'s result are pointers,
    /// which this project's safe code reaches only through reflection (the
    /// setter writes through the boxed copy's handle). The font atlas then
    /// builds itself at the first <c>NewFrame</c>, as for a renderer that
    /// takes textures; nothing uploads it.
    /// </summary>
    public static ImGuiContextPtr Create(Vector2 displaySize)
    {
        var context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        var io = ImGui.GetIO();
        typeof(ImGuiIOPtr).GetProperty("IniFilename")!.SetValue(io, null);
        typeof(ImFontAtlasPtr).GetMethod("AddFontDefault", Type.EmptyTypes)!.Invoke(io.Fonts, null);
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        io.DisplaySize = displaySize;
        io.DeltaTime = 1f / 60f;
        return context;
    }
}
