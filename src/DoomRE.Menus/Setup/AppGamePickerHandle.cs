namespace DoomRE;

/// <summary>Live UI handles returned by <see cref="AppGamePickerMenu.Create"/> for scroll and focus coordination.</summary>
public record AppGamePickerHandle(
    EntMut Root,
    EntMut ListViewport,
    BlendScrollHandle ListScroll,
    EntMut FilterField);
