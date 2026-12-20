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

using System.Diagnostics.CodeAnalysis;
using System.DirectoryServices.AccountManagement;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AufBauWerk.Vivendi.Syncer;

internal class MessageException : IOException
{
    public MessageException(string message) : base(message) { }
    public MessageException(string message, Exception innerException) : base(message, innerException) { }
}

internal static class Extensions
{
    private const int MaxMessageSize = 64 * 1024;
    private const int MessageTimeout = 1000; // msec

    private static readonly SecurityIdentifier BuiltinAdministratorsSid = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    public static void EnsureNotAdministrator(this UserPrincipal user)
    {
        if (user.IsMemberOf(user.Context, IdentityType.Sid, BuiltinAdministratorsSid.Value))
        {
            throw new PrincipalOperationException("Operation not allowed on Administrator accounts.");
        }
    }

    [DoesNotReturn]
    public static void LogExceptionAndExit(this ILogger logger, Exception ex)
    {
        logger.LogError(ex, "{Message}", ex.Message);
        Environment.Exit(1);
    }

    public static async Task<T> ReceiveMessageAsync<T>(this PipeStream stream, JsonTypeInfo<T> jsonTypeInfo, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(MessageTimeout);
        try
        {
            byte[] chunk = new byte[4096];
            do
            {
                // NOTE: The first call to ReadAsync must happen connected, i.e.
                //       ReceiveMessageAsync will throw InvalidOperationException.
                int read = await stream.ReadAsync(chunk, cts.Token);
                if (read is 0 || !stream.IsConnected) { throw new MessageException("Incomplete message received."); }
                long newSize = checked(buffer.Length + read);
                if (MaxMessageSize < newSize) { throw new MessageException($"Message too big ({newSize} bytes)."); }
                buffer.Write(chunk, 0, read);
            }
            while (!stream.IsMessageComplete);
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == cts.Token && !cancellationToken.IsCancellationRequested) { throw new MessageException("Transmission took too long.", ex); }
        try { return JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)), jsonTypeInfo) ?? throw new MessageException("JSON null value received."); }
        catch (JsonException ex) { throw new MessageException("Invalid JSON received.", ex); }
    }

    public static async Task SendMessageAsync<T>(this PipeStream stream, T value, JsonTypeInfo<T> jsonTypeInfo, CancellationToken cancellationToken)
    {
        byte[] message = JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
        if (MaxMessageSize < message.Length) { throw new MessageException($"Message too big ({message.Length} bytes)."); }
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(MessageTimeout);
        try { await stream.WriteAsync(message, cts.Token); }
        catch (OperationCanceledException ex) when (ex.CancellationToken == cts.Token && !cancellationToken.IsCancellationRequested) { throw new MessageException("Transmission took too long.", ex); }
    }
}
