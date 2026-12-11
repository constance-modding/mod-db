using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ModDb.Models;

public sealed class ModDbJsonException : Exception
{
    public ModDbJsonException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public static class ModDbJson
{
    private static readonly ModDbJsonContext RelaxedContext = new(
        new JsonSerializerOptions(ModDbJsonContext.Default.Options)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

    public static string SerializeModManifest(ModManifest manifest) =>
        Serialize(manifest, RelaxedContext.ModManifest, nameof(ModManifest));

    public static string SerializeModEntry(ModEntry entry) =>
        Serialize(entry, RelaxedContext.ModEntry, nameof(ModEntry));

    public static string SerializeModDatabase(ModDatabase database) =>
        Serialize(database, RelaxedContext.ModDatabase, nameof(ModDatabase));

    public static string SerializeDatabaseMod(DatabaseMod mod) =>
        Serialize(mod, RelaxedContext.DatabaseMod, nameof(DatabaseMod));

    public static string SerializeDatabaseModVersion(DatabaseModVersion version) =>
        Serialize(version, RelaxedContext.DatabaseModVersion, nameof(DatabaseModVersion));

    public static string SerializeModMetaIndex(ModMetaIndex index) =>
        Serialize(index, RelaxedContext.ModMetaIndex, nameof(ModMetaIndex));

    public static string SerializeModMeta(ModMeta meta) =>
        Serialize(meta, RelaxedContext.ModMeta, nameof(ModMeta));

    public static ModMetaIndex DeserializeModMetaIndex(string json) =>
        Deserialize(json, ModDbJsonContext.Default.ModMetaIndex, nameof(ModMetaIndex));

    public static ModMetaIndex DeserializeModMetaIndex(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.ModMetaIndex, nameof(ModMetaIndex));

    public static ModMeta DeserializeModMeta(string json) =>
        Deserialize(json, ModDbJsonContext.Default.ModMeta, nameof(ModMeta));

    public static ModManifest DeserializeModManifest(string json) =>
        Deserialize(json, ModDbJsonContext.Default.ModManifest, nameof(ModManifest));

    public static ModManifest DeserializeModManifest(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.ModManifest, nameof(ModManifest));

    public static ModEntry DeserializeModEntry(string json) =>
        Deserialize(json, ModDbJsonContext.Default.ModEntry, nameof(ModEntry));

    public static ModEntry DeserializeModEntry(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.ModEntry, nameof(ModEntry));

    public static ModDatabase DeserializeModDatabase(string json) =>
        Deserialize(json, ModDbJsonContext.Default.ModDatabase, nameof(ModDatabase));

    public static ModDatabase DeserializeModDatabase(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.ModDatabase, nameof(ModDatabase));

    public static DatabaseMod DeserializeDatabaseMod(string json) =>
        Deserialize(json, ModDbJsonContext.Default.DatabaseMod, nameof(DatabaseMod));

    public static DatabaseMod DeserializeDatabaseMod(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.DatabaseMod, nameof(DatabaseMod));

    public static DatabaseModVersion DeserializeDatabaseModVersion(string json) =>
        Deserialize(json, ModDbJsonContext.Default.DatabaseModVersion, nameof(DatabaseModVersion));

    public static DatabaseModVersion DeserializeDatabaseModVersion(Stream stream) =>
        Deserialize(stream, ModDbJsonContext.Default.DatabaseModVersion, nameof(DatabaseModVersion));

    private static string Serialize<T>(T value, JsonTypeInfo<T> typeInfo, string typeName)
    {
        try
        {
            return JsonSerializer.Serialize(value, typeInfo);
        }
        catch (JsonException ex)
        {
            throw new ModDbJsonException($"Failed to serialize {typeName}.", ex);
        }
    }

    private static T Deserialize<T>(string json, JsonTypeInfo<T> typeInfo, string typeName)
    {
        try
        {
            T? result = JsonSerializer.Deserialize(json, typeInfo);
            return result ?? throw new ModDbJsonException(
                $"Failed to deserialize {typeName}: the document is null or empty.",
                new JsonException("The JSON document deserialized to null."));
        }
        catch (JsonException ex)
        {
            throw new ModDbJsonException($"Failed to deserialize {typeName}.", ex);
        }
    }

    private static T Deserialize<T>(Stream stream, JsonTypeInfo<T> typeInfo, string typeName)
    {
        try
        {
            T? result = JsonSerializer.Deserialize(stream, typeInfo);
            return result ?? throw new ModDbJsonException(
                $"Failed to deserialize {typeName}: the stream is empty.",
                new JsonException("The JSON stream deserialized to null."));
        }
        catch (JsonException ex)
        {
            throw new ModDbJsonException($"Failed to deserialize {typeName}.", ex);
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true)]
[JsonSerializable(typeof(ModManifest))]
[JsonSerializable(typeof(ModEntry))]
[JsonSerializable(typeof(PinnedSource))]
[JsonSerializable(typeof(ModDatabase))]
[JsonSerializable(typeof(DatabaseMod))]
[JsonSerializable(typeof(DatabaseModVersion))]
[JsonSerializable(typeof(ModMetaIndex))]
[JsonSerializable(typeof(ModMeta))]
internal partial class ModDbJsonContext : JsonSerializerContext
{
}