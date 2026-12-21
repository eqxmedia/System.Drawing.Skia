using System.Runtime.Serialization;

namespace System.Drawing.Printing;

/// <summary>
/// Represents the exception that is thrown when you try to access a printer using printer settings that are not valid.
/// </summary>
[Serializable]
public class InvalidPrinterException : SystemException
{
    private readonly string? _fileName;

    /// <summary>Initializes a new instance of the <see cref="InvalidPrinterException"/> class.</summary>
    public InvalidPrinterException(PrinterSettings? settings)
        : base(GenerateMessage(settings))
    {
        _fileName = settings?.PrinterName;
    }

    /// <summary>Initializes a new instance of the <see cref="InvalidPrinterException"/> class with serialized data.</summary>
    [Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051")]
    protected InvalidPrinterException(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
        _fileName = info.GetString("fileName");
    }

    /// <inheritdoc/>
    [Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051")]
    public override void GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.GetObjectData(info, context);
        info.AddValue("fileName", _fileName);
    }

    private static string GenerateMessage(PrinterSettings? settings)
    {
        if (settings is null || string.IsNullOrEmpty(settings.PrinterName))
        {
            return "No printers are installed.";
        }

        return $"Settings to access printer '{settings.PrinterName}' are not valid.";
    }
}
