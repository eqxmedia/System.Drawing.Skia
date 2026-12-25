using System.Drawing.Imaging;

namespace System.Drawing.Internals;

internal readonly struct MetafileRecordEntry
{
    public MetafileRecordEntry(EmfPlusRecordType recordType, int flags, byte[] data)
    {
        RecordType = recordType;
        Flags = flags;
        Data = data;
    }

    public EmfPlusRecordType RecordType { get; }

    public int Flags { get; }

    public byte[] Data { get; }
}
