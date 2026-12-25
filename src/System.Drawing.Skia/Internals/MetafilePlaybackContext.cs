using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Text;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class MetafilePlaybackContext : IDisposable
{
    private const uint StockObjectFlag = 0x8000_0000u;

    private sealed class GdiPenInfo
    {
        public uint Style;
        public float Width;
        public SKColor Color;
    }

    private sealed class GdiBrushInfo
    {
        public uint Style; // 0 = BS_SOLID, 1 = BS_NULL
        public SKColor Color;
    }

    private sealed class GdiFontInfo
    {
        public string FamilyName = "Arial";
        public float PixelSize = 14f;
        public bool Bold;
        public bool Italic;
    }

    private readonly struct SavedDcState
    {
        public required PointF WindowOrg { get; init; }
        public required SizeF WindowExt { get; init; }
        public required PointF ViewportOrg { get; init; }
        public required SizeF ViewportExt { get; init; }
        public required SKMatrix WorldTransform { get; init; }
        public required SKPoint CurrentPos { get; init; }
        public required GdiPenInfo Pen { get; init; }
        public required GdiBrushInfo Brush { get; init; }
        public required GdiFontInfo Font { get; init; }
        public required SKColor TextColor { get; init; }
        public required SKColor BkColor { get; init; }
        public required int BkMode { get; init; }
        public required SKPathFillType FillType { get; init; }
        public required int CanvasSaveCount { get; init; }
    }

    private readonly SKCanvas _canvas;
    private readonly SKMatrix _targetBaseMatrix;
    private readonly PointF _boundsOrigin;
    private readonly Dictionary<uint, object> _objects = [];
    private readonly Stack<SavedDcState> _dcStack = [];

    private PointF _windowOrg;
    private SizeF _windowExt = new(1f, 1f);
    private PointF _viewportOrg;
    private SizeF _viewportExt = new(1f, 1f);
    private bool _hasWindowViewportMapping;
    private SKMatrix _worldTransform = SKMatrix.Identity;
    private SKPoint _currentPos;
    private GdiPenInfo _pen = new() { Style = 0, Width = 1f, Color = SKColors.Black };
    private GdiBrushInfo _brush = new() { Style = 0, Color = SKColors.White };
    private GdiFontInfo _font = new();
    private SKColor _textColor = SKColors.Black;
    private SKColor _bkColor = SKColors.White;
    private int _bkMode = 1; // TRANSPARENT = 1, OPAQUE = 2
    private SKPathFillType _polyFillType = SKPathFillType.EvenOdd;
    private SKPath? _activePath;
    private bool _inPathBracket;
    private uint _nextWmfIndex;

    public MetafilePlaybackContext(SKCanvas canvas, SKMatrix targetBaseMatrix, Rectangle logicalBounds)
    {
        _canvas = canvas;
        _targetBaseMatrix = targetBaseMatrix;
        _boundsOrigin = new PointF(logicalBounds.Left, logicalBounds.Top);
        float extW = Math.Max(1, logicalBounds.Width);
        float extH = Math.Max(1, logicalBounds.Height);
        _windowExt = new SizeF(extW, extH);
        _viewportExt = new SizeF(extW, extH);
        ApplyEffectiveTransform();
    }

    public void PlayRecord(EmfPlusRecordType recordType, int flags, ReadOnlySpan<byte> data)
    {
        if ((int)recordType >= (int)EmfPlusRecordType.WmfRecordBase)
        {
            PlayWmfRecord(recordType, data);
            return;
        }

        PlayEmfRecord(recordType, data);
    }

    public void Dispose()
    {
        _activePath?.Dispose();
        _activePath = null;
        _objects.Clear();
        _dcStack.Clear();
    }

    private void PlayEmfRecord(EmfPlusRecordType recordType, ReadOnlySpan<byte> data)
    {
        switch (recordType)
        {
            case EmfPlusRecordType.EmfSetWindowOrgEx when data.Length >= 8:
                {
                    _windowOrg = new PointF(ReadI32(data, 0), ReadI32(data, 4));
                    _hasWindowViewportMapping = true;
                    ApplyEffectiveTransform();
                    break;
                }

            case EmfPlusRecordType.EmfSetWindowExtEx when data.Length >= 8:
                {
                    int cx = ReadI32(data, 0);
                    int cy = ReadI32(data, 4);
                    if (cx != 0 && cy != 0)
                    {
                        _windowExt = new SizeF(cx, cy);
                        _hasWindowViewportMapping = true;
                        ApplyEffectiveTransform();
                    }

                    break;
                }

            case EmfPlusRecordType.EmfSetViewportOrgEx when data.Length >= 8:
                {
                    _viewportOrg = new PointF(ReadI32(data, 0), ReadI32(data, 4));
                    _hasWindowViewportMapping = true;
                    ApplyEffectiveTransform();
                    break;
                }

            case EmfPlusRecordType.EmfSetViewportExtEx when data.Length >= 8:
                {
                    int cx = ReadI32(data, 0);
                    int cy = ReadI32(data, 4);
                    if (cx != 0 && cy != 0)
                    {
                        _viewportExt = new SizeF(cx, cy);
                        _hasWindowViewportMapping = true;
                        ApplyEffectiveTransform();
                    }

                    break;
                }

            case EmfPlusRecordType.EmfSetWorldTransform when data.Length >= 24:
                {
                    _worldTransform = ReadXForm(data, 0);
                    ApplyEffectiveTransform();
                    break;
                }

            case EmfPlusRecordType.EmfModifyWorldTransform when data.Length >= 28:
                {
                    SKMatrix xf = ReadXForm(data, 0);
                    uint mode = ReadU32(data, 24);
                    _worldTransform = mode switch
                    {
                        1 => SKMatrix.Identity, // MWT_IDENTITY
                        2 => _worldTransform.PreConcat(xf), // MWT_LEFTMULTIPLY
                        3 => xf.PreConcat(_worldTransform), // MWT_RIGHTMULTIPLY
                        _ => xf,
                    };
                    ApplyEffectiveTransform();
                    break;
                }

            case EmfPlusRecordType.EmfSaveDC:
                {
                    SaveDc();
                    break;
                }

            case EmfPlusRecordType.EmfRestoreDC:
                {
                    int rel = data.Length >= 4 ? ReadI32(data, 0) : -1;
                    RestoreDc(rel);
                    break;
                }

            case EmfPlusRecordType.EmfSetTextColor when data.Length >= 4:
                {
                    _textColor = ReadColorRef(data, 0);
                    break;
                }

            case EmfPlusRecordType.EmfSetBkColor when data.Length >= 4:
                {
                    _bkColor = ReadColorRef(data, 0);
                    break;
                }

            case EmfPlusRecordType.EmfSetBkMode when data.Length >= 4:
                {
                    _bkMode = ReadI32(data, 0);
                    break;
                }

            case EmfPlusRecordType.EmfSetPolyFillMode when data.Length >= 4:
                {
                    int mode = ReadI32(data, 0);
                    _polyFillType = mode == 2 ? SKPathFillType.Winding : SKPathFillType.EvenOdd;
                    break;
                }

            case EmfPlusRecordType.EmfCreatePen when data.Length >= 20:
                {
                    uint ihPen = ReadU32(data, 0);
                    uint penStyle = ReadU32(data, 4);
                    int widthX = ReadI32(data, 8);
                    SKColor color = ReadColorRef(data, 16);
                    _objects[ihPen] = new GdiPenInfo
                    {
                        Style = penStyle & 0x0Fu,
                        Width = Math.Max(1f, Math.Abs(widthX)),
                        Color = color,
                    };
                    break;
                }

            case EmfPlusRecordType.EmfExtCreatePen when data.Length >= 44:
                {
                    uint ihPen = ReadU32(data, 0);
                    uint penStyle = ReadU32(data, 20);
                    uint width = ReadU32(data, 24);
                    uint brushStyle = ReadU32(data, 28);
                    SKColor color = ReadColorRef(data, 32);
                    _objects[ihPen] = new GdiPenInfo
                    {
                        Style = brushStyle == 1 ? 5u : (penStyle & 0x0Fu),
                        Width = Math.Max(1f, width),
                        Color = color,
                    };
                    break;
                }

            case EmfPlusRecordType.EmfCreateBrushIndirect when data.Length >= 16:
                {
                    uint ihBrush = ReadU32(data, 0);
                    uint brushStyle = ReadU32(data, 4);
                    SKColor color = ReadColorRef(data, 8);
                    _objects[ihBrush] = new GdiBrushInfo
                    {
                        Style = brushStyle,
                        Color = color,
                    };
                    break;
                }

            case EmfPlusRecordType.EmfExtCreateFontIndirect when data.Length >= 96:
                {
                    uint ihFont = ReadU32(data, 0);
                    int lfHeight = ReadI32(data, 4);
                    int lfWeight = ReadI32(data, 20);
                    byte lfItalic = data[24];
                    int nameBytes = Math.Min(64, data.Length - 32);
                    string face = Encoding.Unicode.GetString(data.Slice(32, nameBytes)).Split('\0')[0];
                    if (string.IsNullOrWhiteSpace(face))
                    {
                        face = "Arial";
                    }

                    _objects[ihFont] = new GdiFontInfo
                    {
                        FamilyName = face,
                        PixelSize = lfHeight != 0 ? Math.Abs(lfHeight) : 14f,
                        Bold = lfWeight >= 600,
                        Italic = lfItalic != 0,
                    };
                    break;
                }

            case EmfPlusRecordType.EmfSelectObject when data.Length >= 4:
                {
                    SelectGdiObject(ReadU32(data, 0));
                    break;
                }

            case EmfPlusRecordType.EmfDeleteObject when data.Length >= 4:
                {
                    _objects.Remove(ReadU32(data, 0));
                    break;
                }

            case EmfPlusRecordType.EmfMoveToEx when data.Length >= 8:
                {
                    _currentPos = new SKPoint(ReadI32(data, 0), ReadI32(data, 4));
                    if (_inPathBracket)
                    {
                        EnsureActivePath().MoveTo(_currentPos);
                    }

                    break;
                }

            case EmfPlusRecordType.EmfLineTo when data.Length >= 8:
                {
                    var next = new SKPoint(ReadI32(data, 0), ReadI32(data, 4));
                    if (_inPathBracket)
                    {
                        EnsureActivePath().LineTo(next);
                    }
                    else if (TryCreateStrokePaint(out SKPaint? paint))
                    {
                        using (paint)
                        {
                            _canvas.DrawLine(_currentPos, next, paint!);
                        }
                    }

                    _currentPos = next;
                    break;
                }

            case EmfPlusRecordType.EmfRectangle when data.Length >= 16:
                {
                    var rect = new SKRect(ReadI32(data, 0), ReadI32(data, 4), ReadI32(data, 8), ReadI32(data, 12));
                    if (_inPathBracket)
                    {
                        EnsureActivePath().AddRect(rect);
                    }
                    else
                    {
                        FillAndStrokeRect(rect);
                    }

                    break;
                }

            case EmfPlusRecordType.EmfRoundRect when data.Length >= 24:
                {
                    var rect = new SKRect(ReadI32(data, 0), ReadI32(data, 4), ReadI32(data, 8), ReadI32(data, 12));
                    float rx = Math.Abs(ReadI32(data, 16)) * 0.5f;
                    float ry = Math.Abs(ReadI32(data, 20)) * 0.5f;
                    if (_inPathBracket)
                    {
                        EnsureActivePath().AddRoundRect(rect, rx, ry);
                    }
                    else
                    {
                        if (TryCreateFillPaint(out SKPaint? fill))
                        {
                            using (fill)
                            {
                                _canvas.DrawRoundRect(rect, rx, ry, fill!);
                            }
                        }

                        if (TryCreateStrokePaint(out SKPaint? stroke))
                        {
                            using (stroke)
                            {
                                _canvas.DrawRoundRect(rect, rx, ry, stroke!);
                            }
                        }
                    }

                    break;
                }

            case EmfPlusRecordType.EmfEllipse when data.Length >= 16:
                {
                    var rect = new SKRect(ReadI32(data, 0), ReadI32(data, 4), ReadI32(data, 8), ReadI32(data, 12));
                    if (_inPathBracket)
                    {
                        EnsureActivePath().AddOval(rect);
                    }
                    else
                    {
                        if (TryCreateFillPaint(out SKPaint? fill))
                        {
                            using (fill)
                            {
                                _canvas.DrawOval(rect, fill!);
                            }
                        }

                        if (TryCreateStrokePaint(out SKPaint? stroke))
                        {
                            using (stroke)
                            {
                                _canvas.DrawOval(rect, stroke!);
                            }
                        }
                    }

                    break;
                }

            case EmfPlusRecordType.EmfPolygon:
            case EmfPlusRecordType.EmfPolyline:
            case EmfPlusRecordType.EmfPolyLineTo:
                {
                    PlayPolyPoints32(recordType, data);
                    break;
                }

            case EmfPlusRecordType.EmfPolygon16:
            case EmfPlusRecordType.EmfPolyline16:
            case EmfPlusRecordType.EmfPolylineTo16:
                {
                    PlayPolyPoints16(recordType, data);
                    break;
                }

            case EmfPlusRecordType.EmfPolyBezier:
            case EmfPlusRecordType.EmfPolyBezierTo:
                {
                    PlayBezierPoints32(recordType == EmfPlusRecordType.EmfPolyBezierTo, data);
                    break;
                }

            case EmfPlusRecordType.EmfPolyBezier16:
            case EmfPlusRecordType.EmfPolyBezierTo16:
                {
                    PlayBezierPoints16(recordType == EmfPlusRecordType.EmfPolyBezierTo16, data);
                    break;
                }

            case EmfPlusRecordType.EmfBeginPath:
                {
                    _activePath?.Dispose();
                    _activePath = new SKPath { FillType = _polyFillType };
                    _inPathBracket = true;
                    break;
                }

            case EmfPlusRecordType.EmfEndPath:
                {
                    _inPathBracket = false;
                    break;
                }

            case EmfPlusRecordType.EmfCloseFigure:
                {
                    _activePath?.Close();
                    break;
                }

            case EmfPlusRecordType.EmfFillPath:
            case EmfPlusRecordType.EmfStrokePath:
            case EmfPlusRecordType.EmfStrokeAndFillPath:
                {
                    if (_activePath is not null)
                    {
                        _activePath.FillType = _polyFillType;
                        if (recordType is EmfPlusRecordType.EmfFillPath or EmfPlusRecordType.EmfStrokeAndFillPath
                            && TryCreateFillPaint(out SKPaint? fill))
                        {
                            using (fill)
                            {
                                _canvas.DrawPath(_activePath, fill!);
                            }
                        }

                        if (recordType is EmfPlusRecordType.EmfStrokePath or EmfPlusRecordType.EmfStrokeAndFillPath
                            && TryCreateStrokePaint(out SKPaint? stroke))
                        {
                            using (stroke)
                            {
                                _canvas.DrawPath(_activePath, stroke!);
                            }
                        }

                        _activePath.Dispose();
                        _activePath = null;
                    }

                    break;
                }

            case EmfPlusRecordType.EmfIntersectClipRect when data.Length >= 16:
                {
                    var clip = new SKRect(ReadI32(data, 0), ReadI32(data, 4), ReadI32(data, 8), ReadI32(data, 12));
                    _canvas.ClipRect(clip, SKClipOperation.Intersect);
                    break;
                }

            case EmfPlusRecordType.EmfExcludeClipRect when data.Length >= 16:
                {
                    var clip = new SKRect(ReadI32(data, 0), ReadI32(data, 4), ReadI32(data, 8), ReadI32(data, 12));
                    _canvas.ClipRect(clip, SKClipOperation.Difference);
                    break;
                }

            case EmfPlusRecordType.EmfExtTextOutW:
            case EmfPlusRecordType.EmfExtTextOutA:
                {
                    PlayEmfExtTextOut(recordType == EmfPlusRecordType.EmfExtTextOutW, data);
                    break;
                }

            case EmfPlusRecordType.EmfStretchDIBits:
                {
                    PlayEmfStretchDiBits(data);
                    break;
                }
        }
    }

    private void PlayWmfRecord(EmfPlusRecordType recordType, ReadOnlySpan<byte> data)
    {
        switch (recordType)
        {
            case EmfPlusRecordType.WmfSetWindowOrg when data.Length >= 4:
                {
                    short y = ReadI16(data, 0);
                    short x = ReadI16(data, 2);
                    _windowOrg = new PointF(x, y);
                    _hasWindowViewportMapping = true;
                    ApplyEffectiveTransform();
                    break;
                }

            case EmfPlusRecordType.WmfSetWindowExt when data.Length >= 4:
                {
                    short cy = ReadI16(data, 0);
                    short cx = ReadI16(data, 2);
                    if (cx != 0 && cy != 0)
                    {
                        _windowExt = new SizeF(cx, cy);
                        _hasWindowViewportMapping = true;
                        ApplyEffectiveTransform();
                    }

                    break;
                }

            case EmfPlusRecordType.WmfSaveDC:
                {
                    SaveDc();
                    break;
                }

            case EmfPlusRecordType.WmfRestoreDC:
                {
                    int rel = data.Length >= 2 ? ReadI16(data, 0) : -1;
                    RestoreDc(rel);
                    break;
                }

            case EmfPlusRecordType.WmfCreatePenIndirect when data.Length >= 10:
                {
                    ushort style = ReadU16(data, 0);
                    short widthX = ReadI16(data, 2);
                    SKColor color = ReadColorRef(data, 6);
                    AllocateWmfObject(new GdiPenInfo
                    {
                        Style = style & 0x0Fu,
                        Width = Math.Max(1f, Math.Abs((int)widthX)),
                        Color = color,
                    });
                    break;
                }

            case EmfPlusRecordType.WmfCreateBrushIndirect when data.Length >= 6:
                {
                    ushort style = ReadU16(data, 0);
                    SKColor color = ReadColorRef(data, 2);
                    AllocateWmfObject(new GdiBrushInfo
                    {
                        Style = style,
                        Color = color,
                    });
                    break;
                }

            case EmfPlusRecordType.WmfCreateFontIndirect when data.Length >= 18:
                {
                    short height = ReadI16(data, 0);
                    short weight = ReadI16(data, 8);
                    byte italic = data[10];
                    string face = data.Length > 18
                        ? Encoding.ASCII.GetString(data[18..]).Split('\0')[0]
                        : "Arial";
                    AllocateWmfObject(new GdiFontInfo
                    {
                        FamilyName = string.IsNullOrWhiteSpace(face) ? "Arial" : face,
                        PixelSize = height != 0 ? Math.Abs((int)height) : 14f,
                        Bold = weight >= 600,
                        Italic = italic != 0,
                    });
                    break;
                }

            case EmfPlusRecordType.WmfSelectObject when data.Length >= 2:
                {
                    SelectGdiObject(ReadU16(data, 0));
                    break;
                }

            case EmfPlusRecordType.WmfDeleteObject when data.Length >= 2:
                {
                    _objects.Remove(ReadU16(data, 0));
                    break;
                }

            case EmfPlusRecordType.WmfSetTextColor when data.Length >= 4:
                {
                    _textColor = ReadColorRef(data, 0);
                    break;
                }

            case EmfPlusRecordType.WmfSetBkColor when data.Length >= 4:
                {
                    _bkColor = ReadColorRef(data, 0);
                    break;
                }

            case EmfPlusRecordType.WmfSetBkMode when data.Length >= 2:
                {
                    _bkMode = ReadU16(data, 0);
                    break;
                }

            case EmfPlusRecordType.WmfMoveTo when data.Length >= 4:
                {
                    _currentPos = new SKPoint(ReadI16(data, 2), ReadI16(data, 0));
                    break;
                }

            case EmfPlusRecordType.WmfLineTo when data.Length >= 4:
                {
                    var next = new SKPoint(ReadI16(data, 2), ReadI16(data, 0));
                    if (TryCreateStrokePaint(out SKPaint? stroke))
                    {
                        using (stroke)
                        {
                            _canvas.DrawLine(_currentPos, next, stroke!);
                        }
                    }

                    _currentPos = next;
                    break;
                }

            case EmfPlusRecordType.WmfRectangle when data.Length >= 8:
                {
                    // WMF Rectangle parameters are (Bottom, Right, Top, Left)
                    short bottom = ReadI16(data, 0);
                    short right = ReadI16(data, 2);
                    short top = ReadI16(data, 4);
                    short left = ReadI16(data, 6);
                    FillAndStrokeRect(new SKRect(left, top, right, bottom));
                    break;
                }

            case EmfPlusRecordType.WmfEllipse when data.Length >= 8:
                {
                    short bottom = ReadI16(data, 0);
                    short right = ReadI16(data, 2);
                    short top = ReadI16(data, 4);
                    short left = ReadI16(data, 6);
                    var rect = new SKRect(left, top, right, bottom);
                    if (TryCreateFillPaint(out SKPaint? fill))
                    {
                        using (fill)
                        {
                            _canvas.DrawOval(rect, fill!);
                        }
                    }

                    if (TryCreateStrokePaint(out SKPaint? stroke))
                    {
                        using (stroke)
                        {
                            _canvas.DrawOval(rect, stroke!);
                        }
                    }

                    break;
                }

            case EmfPlusRecordType.WmfPolygon:
            case EmfPlusRecordType.WmfPolyline:
                {
                    if (data.Length >= 2)
                    {
                        int count = ReadU16(data, 0);
                        if (count >= 2 && data.Length >= 2 + (count * 4))
                        {
                            using var path = new SKPath { FillType = _polyFillType };
                            path.MoveTo(ReadI16(data, 2), ReadI16(data, 4));
                            for (int i = 1; i < count; i++)
                            {
                                path.LineTo(ReadI16(data, 2 + (i * 4)), ReadI16(data, 4 + (i * 4)));
                            }

                            if (recordType == EmfPlusRecordType.WmfPolygon)
                            {
                                path.Close();
                                if (TryCreateFillPaint(out SKPaint? fill))
                                {
                                    using (fill)
                                    {
                                        _canvas.DrawPath(path, fill!);
                                    }
                                }
                            }

                            if (TryCreateStrokePaint(out SKPaint? stroke))
                            {
                                using (stroke)
                                {
                                    _canvas.DrawPath(path, stroke!);
                                }
                            }
                        }
                    }

                    break;
                }
        }
    }

    private void PlayPolyPoints32(EmfPlusRecordType type, ReadOnlySpan<byte> data)
    {
        if (data.Length < 20)
        {
            return;
        }

        uint count = ReadU32(data, 16);
        if (count == 0 || data.Length < 20 + (count * 8))
        {
            return;
        }

        bool isPolyTo = type == EmfPlusRecordType.EmfPolyLineTo;
        bool isPolygon = type == EmfPlusRecordType.EmfPolygon;

        if (_inPathBracket)
        {
            SKPath active = EnsureActivePath();
            int start = 0;
            if (!isPolyTo)
            {
                active.MoveTo(ReadI32(data, 20), ReadI32(data, 24));
                start = 1;
            }

            for (int i = start; i < count; i++)
            {
                var pt = new SKPoint(ReadI32(data, 20 + (i * 8)), ReadI32(data, 24 + (i * 8)));
                active.LineTo(pt);
                _currentPos = pt;
            }

            if (isPolygon)
            {
                active.Close();
            }

            return;
        }

        using var path = new SKPath { FillType = _polyFillType };
        int idx = 0;
        if (isPolyTo)
        {
            path.MoveTo(_currentPos);
        }
        else
        {
            path.MoveTo(ReadI32(data, 20), ReadI32(data, 24));
            idx = 1;
        }

        for (int i = idx; i < count; i++)
        {
            var pt = new SKPoint(ReadI32(data, 20 + (i * 8)), ReadI32(data, 24 + (i * 8)));
            path.LineTo(pt);
            if (isPolyTo)
            {
                _currentPos = pt;
            }
        }

        if (isPolygon)
        {
            path.Close();
            if (TryCreateFillPaint(out SKPaint? fill))
            {
                using (fill)
                {
                    _canvas.DrawPath(path, fill!);
                }
            }
        }

        if (TryCreateStrokePaint(out SKPaint? stroke))
        {
            using (stroke)
            {
                _canvas.DrawPath(path, stroke!);
            }
        }
    }

    private void PlayPolyPoints16(EmfPlusRecordType type, ReadOnlySpan<byte> data)
    {
        if (data.Length < 20)
        {
            return;
        }

        uint count = ReadU32(data, 16);
        if (count == 0 || data.Length < 20 + (count * 4))
        {
            return;
        }

        bool isPolyTo = type == EmfPlusRecordType.EmfPolylineTo16;
        bool isPolygon = type == EmfPlusRecordType.EmfPolygon16;

        if (_inPathBracket)
        {
            SKPath active = EnsureActivePath();
            int start = 0;
            if (!isPolyTo)
            {
                active.MoveTo(ReadI16(data, 20), ReadI16(data, 22));
                start = 1;
            }

            for (int i = start; i < count; i++)
            {
                var pt = new SKPoint(ReadI16(data, 20 + (i * 4)), ReadI16(data, 22 + (i * 4)));
                active.LineTo(pt);
                _currentPos = pt;
            }

            if (isPolygon)
            {
                active.Close();
            }

            return;
        }

        using var path = new SKPath { FillType = _polyFillType };
        int idx = 0;
        if (isPolyTo)
        {
            path.MoveTo(_currentPos);
        }
        else
        {
            path.MoveTo(ReadI16(data, 20), ReadI16(data, 22));
            idx = 1;
        }

        for (int i = idx; i < count; i++)
        {
            var pt = new SKPoint(ReadI16(data, 20 + (i * 4)), ReadI16(data, 22 + (i * 4)));
            path.LineTo(pt);
            if (isPolyTo)
            {
                _currentPos = pt;
            }
        }

        if (isPolygon)
        {
            path.Close();
            if (TryCreateFillPaint(out SKPaint? fill))
            {
                using (fill)
                {
                    _canvas.DrawPath(path, fill!);
                }
            }
        }

        if (TryCreateStrokePaint(out SKPaint? stroke))
        {
            using (stroke)
            {
                _canvas.DrawPath(path, stroke!);
            }
        }
    }

    private void PlayBezierPoints32(bool isBezierTo, ReadOnlySpan<byte> data)
    {
        if (data.Length < 20)
        {
            return;
        }

        uint count = ReadU32(data, 16);
        if (count < (isBezierTo ? 3u : 4u) || data.Length < 20 + (count * 8))
        {
            return;
        }

        SKPath target = _inPathBracket ? EnsureActivePath() : new SKPath();
        try
        {
            int idx = 0;
            if (!isBezierTo)
            {
                target.MoveTo(ReadI32(data, 20), ReadI32(data, 24));
                idx = 1;
            }
            else if (!_inPathBracket)
            {
                target.MoveTo(_currentPos);
            }

            while (idx + 2 < count)
            {
                var c1 = new SKPoint(ReadI32(data, 20 + (idx * 8)), ReadI32(data, 24 + (idx * 8)));
                var c2 = new SKPoint(ReadI32(data, 20 + ((idx + 1) * 8)), ReadI32(data, 24 + ((idx + 1) * 8)));
                var end = new SKPoint(ReadI32(data, 20 + ((idx + 2) * 8)), ReadI32(data, 24 + ((idx + 2) * 8)));
                target.CubicTo(c1, c2, end);
                if (isBezierTo)
                {
                    _currentPos = end;
                }

                idx += 3;
            }

            if (!_inPathBracket && TryCreateStrokePaint(out SKPaint? stroke))
            {
                using (stroke)
                {
                    _canvas.DrawPath(target, stroke!);
                }
            }
        }
        finally
        {
            if (!_inPathBracket)
            {
                target.Dispose();
            }
        }
    }

    private void PlayBezierPoints16(bool isBezierTo, ReadOnlySpan<byte> data)
    {
        if (data.Length < 20)
        {
            return;
        }

        uint count = ReadU32(data, 16);
        if (count < (isBezierTo ? 3u : 4u) || data.Length < 20 + (count * 4))
        {
            return;
        }

        SKPath target = _inPathBracket ? EnsureActivePath() : new SKPath();
        try
        {
            int idx = 0;
            if (!isBezierTo)
            {
                target.MoveTo(ReadI16(data, 20), ReadI16(data, 22));
                idx = 1;
            }
            else if (!_inPathBracket)
            {
                target.MoveTo(_currentPos);
            }

            while (idx + 2 < count)
            {
                var c1 = new SKPoint(ReadI16(data, 20 + (idx * 4)), ReadI16(data, 22 + (idx * 4)));
                var c2 = new SKPoint(ReadI16(data, 20 + ((idx + 1) * 4)), ReadI16(data, 22 + ((idx + 1) * 4)));
                var end = new SKPoint(ReadI16(data, 20 + ((idx + 2) * 4)), ReadI16(data, 22 + ((idx + 2) * 4)));
                target.CubicTo(c1, c2, end);
                if (isBezierTo)
                {
                    _currentPos = end;
                }

                idx += 3;
            }

            if (!_inPathBracket && TryCreateStrokePaint(out SKPaint? stroke))
            {
                using (stroke)
                {
                    _canvas.DrawPath(target, stroke!);
                }
            }
        }
        finally
        {
            if (!_inPathBracket)
            {
                target.Dispose();
            }
        }
    }

    private void PlayEmfExtTextOut(bool isUnicode, ReadOnlySpan<byte> data)
    {
        // payload layout after 8-byte record header:
        // 0..15: rclBounds, 16..19: iGraphicsMode, 20..23: exScale, 24..27: eyScale,
        // 28..35: ptlReference (x, y), 36..39: nChars, 40..43: offString (from start of full EMF record!)
        if (data.Length < 68)
        {
            return;
        }

        int refX = ReadI32(data, 28);
        int refY = ReadI32(data, 32);
        uint nChars = ReadU32(data, 36);
        uint offStringFromRecordStart = ReadU32(data, 40);
        if (nChars == 0 || offStringFromRecordStart < 8)
        {
            return;
        }

        int payloadOffset = (int)offStringFromRecordStart - 8;
        int byteLen = isUnicode ? (int)(nChars * 2) : (int)nChars;
        if (payloadOffset < 0 || payloadOffset + byteLen > data.Length)
        {
            return;
        }

        string text = isUnicode
            ? Encoding.Unicode.GetString(data.Slice(payloadOffset, byteLen))
            : Encoding.Latin1.GetString(data.Slice(payloadOffset, byteLen));

        SKFontStyle skStyle = (_font.Bold, _font.Italic) switch
        {
            (true, true) => SKFontStyle.BoldItalic,
            (true, false) => SKFontStyle.Bold,
            (false, true) => SKFontStyle.Italic,
            _ => SKFontStyle.Normal,
        };

        using SKTypeface? tf = SKTypeface.FromFamilyName(_font.FamilyName, skStyle);
        using var skFont = new SKFont(tf ?? SKTypeface.Default, Math.Max(1f, _font.PixelSize))
        {
            Edging = SKFontEdging.Antialias,
        };

        if (_bkMode == 2)
        {
            float w = skFont.MeasureText(text);
            using var bgPaint = new SKPaint { Color = _bkColor, Style = SKPaintStyle.Fill };
            _canvas.DrawRect(refX, refY, w, _font.PixelSize, bgPaint);
        }

        using var fgPaint = new SKPaint { Color = _textColor, IsAntialias = true };
        SKFontMetrics fm = skFont.Metrics;
        _canvas.DrawText(text, refX, refY - fm.Ascent, skFont, fgPaint);
    }

    private void PlayEmfStretchDiBits(ReadOnlySpan<byte> data)
    {
        // payload layout after 8-byte record header:
        // 0..15: rclBounds, 16..19: xDest, 20..23: yDest, 24..27: xSrc, 28..31: ySrc,
        // 32..35: cxSrc, 36..39: cySrc, 40..43: offBmiSrc, 44..47: cbBmiSrc,
        // 48..51: offBitsSrc, 52..55: cbBitsSrc, 56..59: iUsageSrc, 60..63: dwRop,
        // 64..67: cxDest, 68..71: cyDest
        if (data.Length < 72)
        {
            return;
        }

        int xDest = ReadI32(data, 16);
        int yDest = ReadI32(data, 20);
        int xSrc = ReadI32(data, 24);
        int ySrc = ReadI32(data, 28);
        int cxSrc = ReadI32(data, 32);
        int cySrc = ReadI32(data, 36);
        int offBmi = (int)ReadU32(data, 40) - 8;
        int cbBmi = (int)ReadU32(data, 44);
        int offBits = (int)ReadU32(data, 48) - 8;
        int cbBits = (int)ReadU32(data, 52);
        int cxDest = ReadI32(data, 64);
        int cyDest = ReadI32(data, 68);

        if (offBmi < 0 || cbBmi < 40 || offBmi + cbBmi > data.Length
            || offBits < 0 || cbBits <= 0 || offBits + cbBits > data.Length)
        {
            return;
        }

        ReadOnlySpan<byte> bmi = data.Slice(offBmi, cbBmi);
        ReadOnlySpan<byte> bits = data.Slice(offBits, cbBits);
        using SKBitmap? dib = DecodeDibSection(bmi, bits);
        if (dib is null)
        {
            return;
        }

        var srcRect = cxSrc > 0 && cySrc > 0
            ? new SKRect(xSrc, ySrc, xSrc + cxSrc, ySrc + cySrc)
            : new SKRect(0, 0, dib.Width, dib.Height);
        var dstRect = new SKRect(xDest, yDest, xDest + cxDest, yDest + cyDest);
        dib.SetImmutable();
        using var dibImg = SKImage.FromBitmap(dib);
        _canvas.DrawImage(dibImg, srcRect, dstRect, new SKSamplingOptions(SKFilterMode.Linear));
    }

    private static SKBitmap? DecodeDibSection(ReadOnlySpan<byte> bmi, ReadOnlySpan<byte> bits)
    {
        int width = ReadI32(bmi, 4);
        int rawHeight = ReadI32(bmi, 8);
        ushort bitCount = ReadU16(bmi, 14);
        uint compression = ReadU32(bmi, 16);

        if (compression is 4 or 5) // BI_JPEG / BI_PNG
        {
            return SKBitmap.Decode(bits);
        }

        int height = Math.Abs(rawHeight);
        bool topDown = rawHeight < 0;
        if (width <= 0 || height <= 0 || bitCount is not (24 or 32))
        {
            return null;
        }

        int bytesPerPx = bitCount / 8;
        int srcStride = ((width * bytesPerPx) + 3) & ~3;
        if (bits.Length < srcStride * height)
        {
            return null;
        }

        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var colors = new SKColor[width * height];
        for (int y = 0; y < height; y++)
        {
            int srcRow = topDown ? y : (height - 1 - y);
            int rowStart = srcRow * srcStride;
            int dstRowBase = y * width;
            for (int x = 0; x < width; x++)
            {
                int px = rowStart + (x * bytesPerPx);
                byte b = bits[px];
                byte g = bits[px + 1];
                byte r = bits[px + 2];
                byte a = bytesPerPx == 4 ? bits[px + 3] : (byte)255;
                colors[dstRowBase + x] = new SKColor(r, g, b, a);
            }
        }

        bmp.Pixels = colors;
        return bmp;
    }

    private void FillAndStrokeRect(SKRect rect)
    {
        if (TryCreateFillPaint(out SKPaint? fill))
        {
            using (fill)
            {
                _canvas.DrawRect(rect, fill!);
            }
        }

        if (TryCreateStrokePaint(out SKPaint? stroke))
        {
            using (stroke)
            {
                _canvas.DrawRect(rect, stroke!);
            }
        }
    }

    private bool TryCreateFillPaint(out SKPaint? paint)
    {
        if (_brush.Style == 1) // BS_NULL / HOLLOW_BRUSH
        {
            paint = null;
            return false;
        }

        paint = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            Color = _brush.Color,
            IsAntialias = true,
        };
        return true;
    }

    private bool TryCreateStrokePaint(out SKPaint? paint)
    {
        if (_pen.Style == 5) // PS_NULL
        {
            paint = null;
            return false;
        }

        SKPathEffect? dashEffect = _pen.Style switch
        {
            1 => SKPathEffect.CreateDash([6f, 3f], 0f), // PS_DASH
            2 => SKPathEffect.CreateDash([2f, 2f], 0f), // PS_DOT
            3 => SKPathEffect.CreateDash([6f, 2f, 2f, 2f], 0f), // PS_DASHDOT
            4 => SKPathEffect.CreateDash([6f, 2f, 2f, 2f, 2f, 2f], 0f), // PS_DASHDOTDOT
            _ => null,
        };

        paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1f, _pen.Width),
            Color = _pen.Color,
            PathEffect = dashEffect,
            IsAntialias = true,
        };
        return true;
    }

    private void SelectGdiObject(uint handle)
    {
        if ((handle & StockObjectFlag) != 0)
        {
            uint stockId = handle & ~StockObjectFlag;
            switch (stockId)
            {
                case 0: _brush = new GdiBrushInfo { Style = 0, Color = SKColors.White }; break; // WHITE_BRUSH
                case 1: _brush = new GdiBrushInfo { Style = 0, Color = new SKColor(192, 192, 192) }; break; // LTGRAY_BRUSH
                case 2: _brush = new GdiBrushInfo { Style = 0, Color = new SKColor(128, 128, 128) }; break; // GRAY_BRUSH
                case 3: _brush = new GdiBrushInfo { Style = 0, Color = new SKColor(64, 64, 64) }; break; // DKGRAY_BRUSH
                case 4: _brush = new GdiBrushInfo { Style = 0, Color = SKColors.Black }; break; // BLACK_BRUSH
                case 5: _brush = new GdiBrushInfo { Style = 1, Color = SKColors.Transparent }; break; // NULL_BRUSH
                case 6: _pen = new GdiPenInfo { Style = 0, Width = 1f, Color = SKColors.White }; break; // WHITE_PEN
                case 7: _pen = new GdiPenInfo { Style = 0, Width = 1f, Color = SKColors.Black }; break; // BLACK_PEN
                case 8: _pen = new GdiPenInfo { Style = 5, Width = 0f, Color = SKColors.Transparent }; break; // NULL_PEN
            }

            return;
        }

        if (_objects.TryGetValue(handle, out object? obj))
        {
            switch (obj)
            {
                case GdiPenInfo p: _pen = p; break;
                case GdiBrushInfo b: _brush = b; break;
                case GdiFontInfo f: _font = f; break;
            }
        }
    }

    private void AllocateWmfObject(object obj)
    {
        uint slot = 0;
        while (_objects.ContainsKey(slot))
        {
            slot++;
        }

        _objects[slot] = obj;
        if (slot >= _nextWmfIndex)
        {
            _nextWmfIndex = slot + 1;
        }
    }

    private void SaveDc()
    {
        _dcStack.Push(new SavedDcState
        {
            WindowOrg = _windowOrg,
            WindowExt = _windowExt,
            ViewportOrg = _viewportOrg,
            ViewportExt = _viewportExt,
            WorldTransform = _worldTransform,
            CurrentPos = _currentPos,
            Pen = _pen,
            Brush = _brush,
            Font = _font,
            TextColor = _textColor,
            BkColor = _bkColor,
            BkMode = _bkMode,
            FillType = _polyFillType,
            CanvasSaveCount = _canvas.Save(),
        });
    }

    private void RestoreDc(int relativeLevel)
    {
        int countToPop = relativeLevel < 0 ? Math.Min(_dcStack.Count, -relativeLevel) : 1;
        SavedDcState? last = null;
        for (int i = 0; i < countToPop && _dcStack.Count > 0; i++)
        {
            last = _dcStack.Pop();
        }

        if (last is { } s)
        {
            _windowOrg = s.WindowOrg;
            _windowExt = s.WindowExt;
            _viewportOrg = s.ViewportOrg;
            _viewportExt = s.ViewportExt;
            _worldTransform = s.WorldTransform;
            _currentPos = s.CurrentPos;
            _pen = s.Pen;
            _brush = s.Brush;
            _font = s.Font;
            _textColor = s.TextColor;
            _bkColor = s.BkColor;
            _bkMode = s.BkMode;
            _polyFillType = s.FillType;
            _canvas.RestoreToCount(s.CanvasSaveCount);
            ApplyEffectiveTransform();
        }
    }

    private void ApplyEffectiveTransform()
    {
        SKMatrix m = _targetBaseMatrix;
        if (!_boundsOrigin.IsEmpty)
        {
            m = m.PreConcat(SKMatrix.CreateTranslation(-_boundsOrigin.X, -_boundsOrigin.Y));
        }

        if (_hasWindowViewportMapping && _windowExt.Width != 0f && _windowExt.Height != 0f)
        {
            float sx = _viewportExt.Width / _windowExt.Width;
            float sy = _viewportExt.Height / _windowExt.Height;
            SKMatrix wv = SKMatrix.CreateTranslation(_viewportOrg.X, _viewportOrg.Y)
                .PreConcat(SKMatrix.CreateScale(sx, sy))
                .PreConcat(SKMatrix.CreateTranslation(-_windowOrg.X, -_windowOrg.Y));
            m = m.PreConcat(wv);
        }

        if (!_worldTransform.IsIdentity)
        {
            m = m.PreConcat(_worldTransform);
        }

        _canvas.SetMatrix(m);
    }

    private SKPath EnsureActivePath()
        => _activePath ??= new SKPath { FillType = _polyFillType };

    private static SKMatrix ReadXForm(ReadOnlySpan<byte> data, int offset)
    {
        float m11 = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4));
        float m12 = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 4, 4));
        float m21 = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 8, 4));
        float m22 = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 12, 4));
        float dx = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 16, 4));
        float dy = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 20, 4));
        return new SKMatrix(m11, m21, dx, m12, m22, dy, 0f, 0f, 1f);
    }

    private static SKColor ReadColorRef(ReadOnlySpan<byte> data, int offset)
        => new(data[offset], data[offset + 1], data[offset + 2], 255);

    private static short ReadI16(ReadOnlySpan<byte> data, int offset)
        => BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset, 2));

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset)
        => BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));

    private static int ReadI32(ReadOnlySpan<byte> data, int offset)
        => BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));

    private static uint ReadU32(ReadOnlySpan<byte> data, int offset)
        => BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
}
