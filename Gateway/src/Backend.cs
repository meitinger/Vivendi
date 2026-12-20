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

public class Backend(ILogger<Backend> logger)
{
    public const int MaxMessageSize = 64 * 1024;

    private static async Task<T> ReadMessageAsync<T>(PipeStream stream, JsonTypeInfo<T> jsonTypeInfo, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        byte[] chunk = new byte[4096];
        do
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read is 0) { throw new EndOfStreamException("Incomplete message received."); }
            long newSize = checked(buffer.Length + read);
            if (MaxMessageSize < newSize) { throw new InvalidDataException($"Message too large ({newSize} bytes)."); }
            buffer.Write(chunk, 0, read);
        }
        while (!stream.IsMessageComplete);
        return JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)), jsonTypeInfo) ?? throw new InvalidDataException("JSON null value received.");
    }

    public async Task<Result?> TryGetCredentialsAsync(byte[] message, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(message.Length, MaxMessageSize);
        try
        {
            using NamedPipeClientStream stream = new(".", "VivendiRemoteApp", PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None);
            await stream.ConnectAsync(cancellationToken);
            stream.ReadMode = PipeTransmissionMode.Message;
            await stream.WriteAsync(message, cancellationToken);
            return await ReadMessageAsync(stream, SerializerContext.Default.Result, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Getting credentials from backend failed.");
            return null;
        }
    }
}
