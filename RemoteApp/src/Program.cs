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

using AufBauWerk.Vivendi.RemoteApp;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;
using System.Diagnostics;

nint parent = 0;
try
{
    // show the progress dialog
    int processId;
    using (Progress progress = new(title: Settings.Instance.Title, description: Settings.Instance.EndpointUri.Host))
    {
        try
        {
            parent = progress.Window switch
            {
                0 => Win32.GetDesktopWindow(),
                nint wnd => wnd
            };

            // create the local app using WAM
            IPublicClientApplication app = await PublicClientApplicationBuilder
                .Create(Settings.Instance.ApplicationId)
                .WithTenantId(Settings.Instance.TenantId)
                .WithDefaultRedirectUri()
                .WithParentActivityOrWindow(() => parent)
                .WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = Settings.Instance.Title })
                .Build()
                .EnableTokenCacheAsync(/* TODO if supported: progress.CancellationToken */);
            progress.CancellationToken.ThrowIfCancellationRequested();

            // authenticate with Entra ID and start the remote app
            Request request = new() { KnownFolders = await KnownFolders.GetCurrentAsync(progress.CancellationToken) };
            Response response = await app.CallEndpointAsync(request, progress.CancellationToken);
            processId = await Mstsc.StartRemoteAppAsync(response.UserName, response.Password, response.RdpFileContent, progress.CancellationToken);
        }
        catch (OperationCanceledException) when (progress.CancellationToken.IsCancellationRequested)
        {
            Environment.ExitCode = Win32.ERROR_CANCELLED;
            return;
        }
    }
    using Process? process = TryGetProcess(processId);
    if (process is null)
    {
        Environment.ExitCode = Win32.ERROR_ABANDONED_WAIT_0;
        return;
    }
    parent = process.MainWindowHandle;
    await process.WaitForExitAsync();
    Environment.ExitCode = process.ExitCode;
}
catch (Exception ex)
{
    Win32.ShowError(parent, ex.Message);
    Environment.ExitCode = ex.HResult;
}

static Process? TryGetProcess(int processId)
{
    try { return Process.GetProcessById(processId); }
    catch (ArgumentException) { return null; }
}
