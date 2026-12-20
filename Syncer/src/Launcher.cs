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

namespace AufBauWerk.Vivendi.Syncer;

internal sealed class LauncherService(ILogger<LauncherService> logger, Settings settings, Database database) : PipeService("VivendiLauncher", PipeDirection.Out, settings.SyncGroupIdentity, settings, logger)
{
    protected override async Task<Result> ExecuteAsync(string requestId, NamedPipeServerStream stream, CancellationToken stoppingToken)
    {
        string userName;
        try { userName = stream.GetImpersonationUserName(); }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "{Request}: Failed to get impersonation user.", requestId);
            return "Cannot verify impersonation user.";
        }
        logger.LogTrace("{Request}: UserName={UserName}", requestId, userName);
        return await database.GetVivendiCredentialAsync(userName, stoppingToken);
    }
}
