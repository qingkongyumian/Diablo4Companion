using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace D4Companion.WebBridge
{
    public static class WebRpcJson
    {
        public static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true
        };
    }

    public static class WebRpcErrorCodes
    {
        public const string InvalidRequest = "INVALID_REQUEST";
        public const string MethodNotFound = "METHOD_NOT_FOUND";
        public const string InvalidParams = "INVALID_PARAMS";
        public const string InternalError = "INTERNAL_ERROR";
    }

    public sealed record WebRpcRequest(
        [property: JsonPropertyName("id")] JsonElement? Id,
        [property: JsonPropertyName("method")] string? Method,
        [property: JsonPropertyName("params")] JsonElement? Params);

    public sealed record WebRpcError(
        [property: JsonPropertyName("code")] string Code,
        [property: JsonPropertyName("message")] string Message,
        [property: JsonPropertyName("data")] object? Data = null);

    public sealed record WebRpcResponse(
        [property: JsonPropertyName("id")] JsonElement? Id,
        [property: JsonPropertyName("result")] object? Result = null,
        [property: JsonPropertyName("error")] WebRpcError? Error = null);

    public sealed record WebRpcEvent(
        [property: JsonPropertyName("event")] string Event,
        [property: JsonPropertyName("data")] object? Data = null);

    public sealed class WebRpcException : Exception
    {
        public string Code { get; }
        public object? ErrorData { get; }

        public WebRpcException(string code, string message, object? data = null)
            : base(message)
        {
            Code = code;
            ErrorData = data;
        }
    }
}
