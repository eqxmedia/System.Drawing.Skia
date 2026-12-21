namespace System.Drawing.Imaging;

/// <summary>Provides a callback method for enumerating metafile records.</summary>
public delegate void PlayRecordCallback(EmfPlusRecordType recordType, int flags, int dataSize, IntPtr recordData);
