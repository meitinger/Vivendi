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

using Microsoft.AspNetCore.Authorization;
using System.Text.Json;

namespace AufBauWerk.Vivendi.Gateway;

internal static partial class Extensions
{
    public static RouteHandlerBuilder MapRemoteAppApi(this IEndpointRouteBuilder app)
    {
        return app.MapPost("/gateway/remoteapp", [Authorize] async (HttpContext context, Backend backend, RdpFile rdpFile) =>
        {
            // verify the request data
            if (context.User?.Identity?.Name is not string userName) { return Results.Challenge(); }
            Request? request;
            if (context.Request.HasFormContentType) { return Results.BadRequest(); }
            try { request = await context.Request.ReadFromJsonAsync(SerializerContext.Default.Request, context.RequestAborted); }
            catch (JsonException) { return Results.BadRequest(); }
            if (request is null) { return Results.BadRequest(); }
            if (request.KnownFolders.Values.Any(string.IsNullOrWhiteSpace)) { return Results.BadRequest(); }
            if (!request.KnownFolders.Values.All(Path.IsPathFullyQualified)) { return Results.BadRequest(); }
            ExternalUser externalUser = new() { UserName = userName, KnownFolders = request.KnownFolders };
            byte[] message = JsonSerializer.SerializeToUtf8Bytes(externalUser, SerializerContext.Default.ExternalUser);
            // NOTE: We might make an estimated earlier to reject sooner, but
            //       this is more of a sanity check for named pipes messages.
            if (Backend.MaxMessageSize < message.Length) { return Results.StatusCode(StatusCodes.Status413RequestEntityTooLarge); }

            // retrieve the RDP file and credential
            byte[] rdpFileContent = await rdpFile.GetContentAsync(context.RequestAborted);
            Result? result;
            using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(30));
                try { result = await backend.TryGetCredentialsAsync(message, cts.Token); }
                catch (OperationCanceledException) when
                (
                    // only catch backend timeouts
                    cts.IsCancellationRequested
                    && !context.RequestAborted.IsCancellationRequested
                )
                { return Results.StatusCode(StatusCodes.Status504GatewayTimeout); }
            }

            // handle other failures
            if (result is null) { return Results.StatusCode(StatusCodes.Status502BadGateway); }
            if (result.Error is not null) { return Results.Text(result.Error, statusCode: StatusCodes.Status502BadGateway); }
            if (result.Credential is null) { return Results.Forbid(); }

            // done
            return Results.Json(Response.Build(result.Credential, rdpFileContent), SerializerContext.Default.Response);
        });
    }
}
