using System.Text.Json.Serialization;

namespace D4Companion.WebBridge
{
    public sealed record WindowStateDto(
        [property: JsonPropertyName("isMaximized")] bool IsMaximized,
        [property: JsonPropertyName("isTopMost")] bool IsTopMost,
        [property: JsonPropertyName("width")] int Width,
        [property: JsonPropertyName("height")] int Height);

    public interface IWebShellWindowController
    {
        string StartRoute { get; }
        string WebViewVersion { get; }
        WindowStateDto GetState();
        WindowStateDto Minimize();
        WindowStateDto ToggleMaximize();
        void CloseWindow();
        void StartDrag();
    }
}
