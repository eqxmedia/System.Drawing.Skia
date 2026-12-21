using System.Drawing;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public interface ITypographyScene
{
    TypographySceneDescriptor Descriptor { get; }
    string? Render(Graphics g, int width, int height, TypographyParameters p);
}
