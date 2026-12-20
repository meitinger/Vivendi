/*
 * AufBauWerk Erweiterungen für Vivendi
 * Copyright (C) 2024  Manuel Meitinger
 * 
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 * 
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 * 
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AufBauWerk.Vivendi.Gateway;

public class RemoteApp(ILogger<RemoteApp> logger, RdpFile rdpFile)
{
    private const int MaxMessageSize = 64 * 1024;

    private static async Task<T> ReadMessageAsync<T>(PipeStream stream, JsonTypeInfo<T> jsonTypeInfo, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        byte[] chunk = new byte[4096];
        do
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read is 0 || !stream.IsConnected) { throw new EndOfStreamException("Incomplete message received."); }
            long newSize = checked(buffer.Length + read);
            if (MaxMessageSize < newSize) { throw new InvalidDataException($"Message too large ({newSize} bytes)."); }
            buffer.Write(chunk, 0, read);
        }
        while (!stream.IsMessageComplete);
        return JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)), jsonTypeInfo) ?? throw new InvalidDataException("JSON null value received.");
    }

    public async Task<IResult> HandlePostAsync(HttpContext context)
    {
        // verify the request data
        if (context.User?.Identity?.Name is not string userName) { return Results.Challenge(); }
        Request? request;
        if (!context.Request.HasJsonContentType()) { return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType); }
        try { request = await context.Request.ReadFromJsonAsync(SerializerContext.Default.Request, context.RequestAborted); }
        catch (JsonException) { return Results.BadRequest(); }
        if (request is null) { return Results.BadRequest(); }
        if (request.KnownFolders.Values.Any(string.IsNullOrWhiteSpace)) { return Results.BadRequest(); }
        if (!request.KnownFolders.Values.All(Path.IsPathFullyQualified)) { return Results.BadRequest(); }
        ExternalUser externalUser = new() { UserName = userName, KnownFolders = request.KnownFolders };
        byte[] message = JsonSerializer.SerializeToUtf8Bytes(externalUser, SerializerContext.Default.ExternalUser);
        // NOTE: We might make an estimated earlier to reject sooner, but
        //       this is more of a sanity check for named pipes messages.
        if (MaxMessageSize < message.Length) { return Results.StatusCode(StatusCodes.Status413RequestEntityTooLarge); }

        // retrieve the RDP file and credential
        byte[] rdpFileContent = await rdpFile.GetContentAsync(context.RequestAborted);
        Result result;
        using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
        {
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using NamedPipeClientStream stream = new(".", "VivendiRemoteApp", PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None);
                await stream.ConnectAsync(cts.Token);
                stream.ReadMode = PipeTransmissionMode.Message;
                await stream.WriteAsync(message, cts.Token);
                result = await ReadMessageAsync(stream, SerializerContext.Default.Result, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // rethrow if the request itself was cancelled
                if (context.RequestAborted.IsCancellationRequested) { throw; }
                logger.LogWarning("Timeout while getting credentials.");
                return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Getting credentials failed.");
                return Results.StatusCode(StatusCodes.Status502BadGateway);
            }
        }

        // handle other failures
        if (result.Error is not null) { return Results.Text(result.Error, statusCode: StatusCodes.Status502BadGateway); }
        if (result.Credential is null) { return Results.Forbid(); }

        // done
        return Results.Json(Response.Build(result.Credential, rdpFileContent), SerializerContext.Default.Response);
    }
}
