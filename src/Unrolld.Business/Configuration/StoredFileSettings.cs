namespace Unrolld.Business.Configuration;

public class StoredFileSettings
{
    public const string SectionName = "FileStorage";
    public string RootPath { get; set; } = string.Empty;
}
