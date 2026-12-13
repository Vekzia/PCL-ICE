namespace PCL;

/// <summary>Compatibility type. Legacy Minio/CE endpoints are never contacted by Ice.</summary>
public sealed class UpdatesMinioModel : IceUpdateSource
{
    public UpdatesMinioModel(string baseUrl, string name = "Minio")
    {
        SourceName = "PCL Ice Edition / GitHub";
    }
}
