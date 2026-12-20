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

using System.DirectoryServices.AccountManagement;

namespace AufBauWerk.Vivendi.Syncer;

internal sealed class CleanupService(ILogger<CleanupService> logger, Settings settings, Database database, UserAccounts userAccounts) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                logger.LogTrace("Cleanup started.");
                foreach (UserPrincipal user in userAccounts.EnumerateSyncedUsers())
                {
                    try
                    {
                        user.EnsureNotAdministrator();
                        string userName = user.SamAccountName ?? throw new InvalidDataException("Missing SAM account name.");
                        if (!await database.IsVivendiUserAsync(userName, stoppingToken))
                        {
                            // NOTE: We do not include the database query in the lock on purpose.
                            //       This means we might delete an account that has just been reactivated.
                            //       Worst-case: The account has to be recreated.
                            if (UserAccounts.TryWithLock(userName, () => user.Delete()))
                            {
                                logger.LogInformation("Windows user '{User}' deleted.", userName);
                            }
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                    catch (Exception ex) { logger.LogWarning(ex, "Maintenance for Windows user '{User}' failed.", user.SamAccountName ?? user.Name); }
                }
                logger.LogTrace("Cleanup ended.");
                await Task.Delay(settings.CleanupInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex) { logger.LogExceptionAndExit(ex); }
    }
}
