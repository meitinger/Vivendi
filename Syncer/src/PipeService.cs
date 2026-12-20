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
using System.Security.AccessControl;
using System.Security.Principal;

namespace AufBauWerk.Vivendi.Syncer;

internal abstract class PipeService(string name, PipeDirection direction, IdentityReference clientIdentity, Settings settings, ILogger<PipeService> logger) : BackgroundService
{
    private static readonly SecurityIdentifier LocalSystemSid = new(WellKnownSidType.LocalSystemSid, null);

    private async Task RunPipeAsync(string workerId, PipeSecurity security, CancellationToken stoppingToken)
    {
        ulong nextRequestId = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                logger.LogTrace("{Worker}: Creating named pipe...", workerId);
                using NamedPipeServerStream stream = NamedPipeServerStreamAcl.Create(name, direction, settings.MaxConcurrency, PipeTransmissionMode.Message, PipeOptions.Asynchronous, inBufferSize: 0, outBufferSize: 0, security);
                try
                {
                    logger.LogTrace("{Worker}: Waiting for connection...", workerId);
                    await stream.WaitForConnectionAsync(stoppingToken);

                    string requestId = $"Request#{nextRequestId++}";
                    logger.LogTrace("{Worker}: Receiving {Request}...", workerId, requestId);
                    Result result;
                    try { result = await ExecuteAsync($"{workerId}@{requestId}", stream, stoppingToken); }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "{Worker}: {Request} failed.", workerId, requestId);
                        result = "Internal error.";
                    }

                    logger.LogTrace("{Worker}: Sending response to {Request} (Error={Error}, UserName={UserName})...", workerId, requestId, result.Error, result.Credential?.UserName);
                    try { await stream.SendMessageAsync(result, SerializerContext.Default.Result, stoppingToken); }
                    catch (IOException ex) { logger.LogWarning(ex, "{Worker}: Send response to {Request} failed.", workerId, requestId); }
                }
                finally
                {
                    logger.LogTrace("{Worker}: Disconnecting... (IsConnected={IsConnected})", workerId, stream.IsConnected);
                    if (stream.IsConnected) { stream.Disconnect(); }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "{Worker} failed.", workerId);
                await Task.Delay(settings.RetryInterval, stoppingToken);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            PipeSecurity security = new();
            PipeAccessRights clientRights = PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize;
            if ((direction & PipeDirection.In) is not 0) { clientRights |= PipeAccessRights.WriteData; }
            if ((direction & PipeDirection.Out) is not 0) { clientRights |= PipeAccessRights.ReadData; }
            security.AddAccessRule(new(LocalSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new(clientIdentity, clientRights, AccessControlType.Allow));
            await Task.WhenAll(Enumerable.Range(0, settings.MaxConcurrency).Select(id => RunPipeAsync($"Worker#{id}", security, stoppingToken)));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex) { logger.LogExceptionAndExit(ex); }
    }

    protected abstract Task<Result> ExecuteAsync(string requestId, NamedPipeServerStream stream, CancellationToken stoppingToken);
}
