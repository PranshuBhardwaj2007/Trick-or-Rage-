#nullable enable

using System;
using Diversion.Editor.Api.AgentApi.Client;

namespace Diversion.Editor.Api
{
    /// <summary>
    /// Exception thrown when an API call to the Diversion agent or core API fails.
    /// Provides a cleaner interface than the generated ApiException.
    /// </summary>
    public class DiversionApiException : Exception
    {
        /// <summary>
        /// HTTP status code of the failed request. 0 indicates a connection failure.
        /// </summary>
        public int StatusCode { get; }

        /// <summary>
        /// Detailed error message from the API response, if available.
        /// </summary>
        public string? Detail { get; }

        /// <summary>
        /// Creates a new DiversionApiException with the specified status code and message.
        /// </summary>
        /// <param name="statusCode">HTTP status code (0 for connection failures).</param>
        /// <param name="message">Error message.</param>
        /// <param name="detail">Optional detailed error message from the API.</param>
        public DiversionApiException(int statusCode, string message, string? detail = null)
            : base(message)
        {
            StatusCode = statusCode;
            Detail = detail;
        }

        /// <summary>
        /// Creates a new DiversionApiException with the specified status code, message, and inner exception.
        /// </summary>
        /// <param name="statusCode">HTTP status code (0 for connection failures).</param>
        /// <param name="message">Error message.</param>
        /// <param name="innerException">The exception that caused this exception.</param>
        /// <param name="detail">Optional detailed error message from the API.</param>
        public DiversionApiException(int statusCode, string message, Exception innerException, string? detail = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
            Detail = detail;
        }

        /// <summary>
        /// Creates a DiversionApiException from a generated ApiException.
        /// </summary>
        /// <param name="ex">The generated ApiException.</param>
        /// <returns>A new DiversionApiException.</returns>
        public static DiversionApiException FromApiException(ApiException ex)
        {
            var detail = ex.ErrorContent?.ToString();
            return new DiversionApiException(ex.ErrorCode, ex.Message, ex, detail);
        }

        /// <summary>
        /// Creates a DiversionApiException from a ConnectionException.
        /// </summary>
        /// <param name="ex">The connection exception.</param>
        /// <returns>A new DiversionApiException with status code 0.</returns>
        public static DiversionApiException FromConnectionException(ConnectionException ex)
        {
            return new DiversionApiException(0, $"Connection failed: {ex.Message}", ex);
        }

        /// <summary>
        /// Creates a DiversionApiException from a Core API ApiException.
        /// </summary>
        /// <param name="ex">The generated Core API ApiException.</param>
        /// <returns>A new DiversionApiException.</returns>
        public static DiversionApiException FromCoreApiException(CoreApi.Client.ApiException ex)
        {
            var detail = ex.ErrorContent?.ToString();
            return new DiversionApiException(ex.ErrorCode, ex.Message, ex, detail);
        }

        /// <summary>
        /// Creates a DiversionApiException from a Core API ConnectionException.
        /// </summary>
        /// <param name="ex">The connection exception.</param>
        /// <returns>A new DiversionApiException with status code 0.</returns>
        public static DiversionApiException FromCoreConnectionException(CoreApi.Client.ConnectionException ex)
        {
            return new DiversionApiException(0, $"Connection failed: {ex.Message}", ex);
        }
    }
}
