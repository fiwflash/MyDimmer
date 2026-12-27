using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDimmer.Core;

public sealed class CliRequest
{
    public string Command { get; set; } = "";
    public string? Target { get; set; }
    public List<string>? Targets { get; set; }
    public int? Value { get; set; }
    public string? Unit { get; set; }
    public string? Name { get; set; }
    public string? Id { get; set; }
    public bool? Enabled { get; set; }
    public bool Save { get; set; }
    public string? Source { get; set; }
    public string? BrightnessMode { get; set; }
    public int? ExpectedBrightness { get; set; }
    public bool Force { get; set; }
    public bool? Verify { get; set; }
    public string? VcpFeature { get; set; }
    public string? VcpValue { get; set; }
}

public sealed class CliResponse
{
    public int ApiVersion { get; set; } = AppInfo.ApiVersion;
    public string ApiRevision { get; set; } = AppInfo.ApiRevision;
    public string[] Capabilities { get; set; } = AppInfo.Capabilities;
    public bool Success { get; set; }
    public bool Partial { get; set; }
    public int ExitCode { get; set; }
    public string? ErrorCode { get; set; }
    public string Message { get; set; } = "";
    public bool AutomationInterrupted { get; set; }
    public List<object>? Displays { get; set; }
    public List<object>? LinkedGroups { get; set; }
    public List<object>? Results { get; set; }
    public List<object>? Presets { get; set; }

    [JsonExtensionData]
    public Dictionary<string, object?> Extra { get; set; } = new();

    public static CliResponse Ok(string message) => new() { Success = true, ExitCode = 0, Message = message };
    public static CliResponse Fail(int exitCode, string message, string? errorCode = null) => new()
    {
        Success = false,
        ExitCode = exitCode,
        ErrorCode = errorCode ?? DefaultErrorCode(exitCode),
        Message = message
    };

    public static string DefaultErrorCode(int exitCode) => exitCode switch
    {
        1 => "invalidArguments",
        2 => "appUnavailable",
        3 => "targetNotFound",
        4 => "unsupportedOperation",
        5 => "operationFailed",
        6 => "partialFailure",
        7 => "timeout",
        _ => "operationFailed"
    };

    public static int ExitCodeForError(string? errorCode) => errorCode switch
    {
        null or "" => 5,
        "invalidArguments" or "invalidVcpCode" or "invalidVcpValue" or "missingVcpValue" or "malformedRequest" => 1,
        "targetNotFound" => 3,
        "unsupportedOperation" or "vcpUnsupported" or "vcpWriteUnsupported" or "vcpUnavailable" or "vcpListFailed" or "multiTargetUnsupportedForVcp" or "forceRequiredForVcp" or "unsupportedCommand" or "hardwareUnavailable" or "vcpUnsupportedValue" => 4,
        "vcpTimeout" or "timeout" => 7,
        _ => 5
    };
}

public static class CliProtocol
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly JsonSerializerOptions PrettyJsonOptions = new(JsonOptions)
    {
        WriteIndented = true
    };
}
