using System.Drawing;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal interface IShowcaseScene
{
    SceneDescriptor Descriptor { get; }
    string? Render(Graphics g, int width, int height, SceneParameters parameters);
}
