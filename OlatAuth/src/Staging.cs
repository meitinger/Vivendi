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

using Microsoft.Extensions.Options;

namespace AufBauWerk.Vivendi.OlatAuth;

public class StagingService(ILogger<StagingService> logger, IOptions<Settings> settings, OpenOlatClient olat, DatabaseClient db) : BackgroundService
{
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                Dictionary<string, OpenOlatManagedUser> managedUsers = (await olat.GetManagedUsersAsync(stoppingToken)).ToDictionary(user => user.ExternalId);
                await foreach (DatabaseUser dbUser in db.GetUsersAsync(stoppingToken))
                {
                    if (!managedUsers.Remove(dbUser.ExternalId))
                    {
                        try
                        {
                            OpenOlatUser olatUser = new()
                            {
                                ExternalId = dbUser.ExternalId,
                                UserName = dbUser.UserName,
                                FirstName = dbUser.FirstName,
                                LastName = dbUser.LastName,
                                EmailAddress = dbUser.EmailAddress,
                            };
                            long identityKey = await olat.PutUserAsync(olatUser, stoppingToken);
                            OpenOlatAuthentication authentication = new()
                            {
                                IdentityKey = identityKey,
                                ProviderName = settings.Value.AuthProvider,
                                UserName = dbUser.UserName,
                            };
                            await olat.PostAuthenticationAsync(authentication, stoppingToken);
                            logger.LogInformation("Staged user '{ExternalId}'.", dbUser.ExternalId);
                        }
                        catch (HttpRequestException ex)
                        {
                            logger.LogWarning(ex, "Failed to stage user '{ExternalId}': {Message}", dbUser.ExternalId, ex);
                        }
                    }
                }
                foreach (OpenOlatManagedUser managedUser in managedUsers.Values)
                {
                    try
                    {
                        if (await olat.DeleteUserAsync(managedUser.IdentityKey, stoppingToken))
                        {
                            logger.LogInformation("Removed user '{ExternalId}'.", managedUser.ExternalId);
                        }
                    }
                    catch (HttpRequestException ex)
                    {
                        logger.LogWarning(ex, "Failed to remove user '{ExternalId}': {Message}", managedUser.ExternalId, ex);
                    }
                }
            }
            catch (OperationCanceledException ex) when (ex.CancellationToken == stoppingToken)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{Message}", ex.Message);
            }
            await Task.Delay(settings.Value.StagingInterval, stoppingToken);
        }
    }
}
