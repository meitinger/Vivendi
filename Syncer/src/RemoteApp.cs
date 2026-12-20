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

internal sealed class RemoteAppService(ILogger<RemoteAppService> logger, Settings settings, Database database, UserAccounts userAccounts) : PipeService("VivendiRemoteApp", PipeDirection.InOut, settings.GatewayUserIdentity, settings, logger)
{
    protected override async Task<Result> ExecuteAsync(NamedPipeServerStream stream, CancellationToken stoppingToken)
    {
        ExternalUser externalUser;
        try { externalUser = await stream.ReceiveMessageAsync(SerializerContext.Default.ExternalUser, stoppingToken); }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Failed to get external user.");
            return ex is MessageException ? ex.Message : "Cannot retrieve user.";
        }
        logger.LogTrace("Request: UserName={UserName} KnownFoldersCount={KnownFoldersCount}", externalUser.UserName, externalUser.KnownFolders.Count);
        string userName = externalUser.UserName;
        int separator = userName.LastIndexOf('@');
        // NOTE: It is up to the Entra administrator to ensure uniqueness across UPN suffixes.
        if (-1 < separator) { userName = userName[..separator]; }
        if (!UserAccounts.IsValidUserName(userName)) { return "User name is invalid."; }
        if (!await database.IsVivendiUserAsync(userName, stoppingToken)) { return null as Credential; }
        return userAccounts.UpsertUser(userName, externalUser);
    }
}
