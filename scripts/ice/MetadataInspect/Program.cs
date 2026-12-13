using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

// Metadata-only: never load or execute an inspected assembly (including foreign RID binaries).
var results = new List<object>();
foreach (var path in args)
{
    using var stream = File.OpenRead(path);
    using var pe = new PEReader(stream);
    if (!pe.HasMetadata) { results.Add(new { path, managed = false }); continue; }
    var md = pe.GetMetadataReader();
    var definition = md.GetAssemblyDefinition();
    var attributes = new Dictionary<string, string?>();
    foreach (var handle in definition.GetCustomAttributes())
    {
        var attr = md.GetCustomAttribute(handle);
        if (attr.Constructor.Kind != HandleKind.MemberReference) continue;
        var constructor = md.GetMemberReference((MemberReferenceHandle)attr.Constructor);
        if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
        var type = md.GetTypeReference((TypeReferenceHandle)constructor.Parent);
        if (md.GetString(type.Namespace) != "System.Reflection" || md.GetString(type.Name) != "AssemblyMetadataAttribute") continue;
        var blob = md.GetBlobReader(attr.Value);
        if (blob.ReadUInt16() != 1) continue;
        var key = blob.ReadSerializedString();
        var value = blob.ReadSerializedString();
        if (key is not null) attributes[key] = value;
    }
    string TypeName(TypeDefinitionHandle handle)
    {
        var type = md.GetTypeDefinition(handle);
        var ns = md.GetString(type.Namespace);
        return (ns.Length > 0 ? ns + "." : "") + md.GetString(type.Name);
    }
    var packedResources = new List<object>();
    foreach (var handle in md.ManifestResources)
    {
        var resource = md.GetManifestResource(handle);
        if (md.GetString(resource.Name) != "!AvaloniaResources") continue;
        if (!resource.Implementation.IsNil) throw new BadImageFormatException("External Avalonia resources: " + path);
        var directory = pe.PEHeaders.CorHeader!.ResourcesDirectory;
        var data = pe.GetSectionData(directory.RelativeVirtualAddress).GetContent(0, directory.Size).ToArray();
        var offset = checked((int)resource.Offset);
        if (offset < 0 || offset > data.Length - 4) throw new BadImageFormatException("Invalid managed resource offset: " + path);
        var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
        if (length < 12 || length > data.Length - offset - 4) throw new BadImageFormatException("Invalid Avalonia resource size: " + path);
        var packed = data.AsSpan(offset + 4, length).ToArray();
        using var packedStream = new MemoryStream(packed, writable: false);
        using var reader = new BinaryReader(packedStream);
        var indexLength = reader.ReadInt32();
        if (indexLength < 8 || indexLength > packed.Length - 4 || reader.ReadInt32() != 2)
            throw new BadImageFormatException("Unsupported Avalonia resource index: " + path);
        var count = reader.ReadInt32();
        if (count < 0 || count > (indexLength - 8) / 9) throw new BadImageFormatException("Invalid Avalonia resource count: " + path);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var resourcePath = reader.ReadString().TrimStart('/');
            var start = reader.ReadInt32();
            var size = reader.ReadInt32();
            var baseOffset = indexLength + 4;
            if (packedStream.Position > baseOffset || !paths.Add(resourcePath) || resourcePath.Length == 0 || start < 0 || size < 0 || start > packed.Length - baseOffset || size > packed.Length - baseOffset - start)
                throw new BadImageFormatException("Invalid Avalonia packed resource entry: " + path);
            packedResources.Add(new { path = resourcePath, size, sha256 = Convert.ToHexStringLower(SHA256.HashData(packed.AsSpan(baseOffset + start, size))) });
        }
        if (packedStream.Position != indexLength + 4) throw new BadImageFormatException("Avalonia index length mismatch: " + path);
    }
    results.Add(new
    {
        path, managed = true, name = md.GetString(definition.Name), version = definition.Version.ToString(),
        machine = pe.PEHeaders.CoffHeader.Machine.ToString(), attributes,
        references = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).Order().ToArray(),
        types = md.TypeDefinitions.Select(TypeName).Order().ToArray(),
        resources = md.ManifestResources.Select(h => md.GetString(md.GetManifestResource(h).Name)).Order().ToArray(),
        avaloniaResources = packedResources
    });
}
Console.WriteLine(JsonSerializer.Serialize(results));
