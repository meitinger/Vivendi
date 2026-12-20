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

using System.Collections.Concurrent;
using System.DirectoryServices.AccountManagement;
using System.Security.Cryptography;
using System.Security.Principal;

namespace AufBauWerk.Vivendi.Syncer;

internal class UserAccounts(ILogger<UserAccounts> logger, Settings settings, KnownFolders knownFolders, Sessions sessions)
{
    private class Unit
    {
        public static readonly Unit Instance = new();
        private Unit() { }
    }

    private static readonly SecurityIdentifier BuiltinRemoteDesktopUsersSid = new(WellKnownSidType.BuiltinRemoteDesktopUsersSid, null);

    private static readonly ConcurrentDictionary<string, Unit> UserLocks = new(StringComparer.OrdinalIgnoreCase);

    private static T? GetPrincipal<T>(Func<PrincipalContext, IdentityType, string, T?> find, PrincipalContext context, string nameOrSid) => UserAccounts.GetIdentity(nameOrSid) switch
    {
        SecurityIdentifier sid => find(context, IdentityType.Sid, sid.Value),
        NTAccount account => find(context, IdentityType.SamAccountName, account.Value),
        _ => throw new NotImplementedException("Unsupported principal type."),
    };

    public static GroupPrincipal GetGroupByNameOrSid(PrincipalContext context, string nameOrSid) => GetPrincipal(GroupPrincipal.FindByIdentity, context, nameOrSid) ?? throw new NoMatchingPrincipalException($"Group '{nameOrSid}' not found.");

    public static UserPrincipal GetUserByNameOrSid(PrincipalContext context, string nameOrSid) => GetPrincipal(UserPrincipal.FindByIdentity, context, nameOrSid) ?? throw new NoMatchingPrincipalException($"User '{nameOrSid}' not found.");

    public static bool IsValidUserName(string userName) =>
        0 < userName.Length
        && userName.Length <= 20 // confirmed
        && !userName.Any(c => char.IsControl(c) || c is '/' or '\\' or '"' or '[' or ']' or ':' or '|' or '<' or '>' or '+' or '=' or ';' or ',' or '?' or '*' or '@') // confirmed with Windows Local Users & Groups dialog
        && !userName.EndsWith('.') // confirmed
        && !userName.StartsWith(' ') // gets trimmed by Windows Local Users & Groups
        && !userName.EndsWith(' '); // trimmed

    public static IdentityReference GetIdentity(string nameOrSid)
    {
        try
        {
            return new SecurityIdentifier(nameOrSid);
        }
        catch (ArgumentException)
        {
            return new NTAccount(nameOrSid);
        }
    }

    public static bool TryWithLock(string userName, Action action)
    {
        if (!UserLocks.TryAdd(userName, Unit.Instance)) { return false; }
        try { action(); }
        finally { UserLocks.Remove(userName, out _); }
        return true;
    }

    private bool UpdateUserProperties(UserPrincipal user, ExternalUser externalUser, bool checkIfNeeded)
    {
        // NOTE: We don't want the random credentials to be valid for long.
        //       One minute should be enough for the client to authenticate.
        //       This doesn't invalidate the password itself, but prevents new
        //       logons until we set another password.
        user.AccountExpirationDate = DateTime.Now + TimeSpan.FromTicks(TimeSpan.TicksPerMinute);
        if (checkIfNeeded)
        {
            bool unmodified =
                user.Enabled is true &&
                user.Description == settings.UserDescription &&
                user.DisplayName == externalUser.UserName &&
                user.PasswordNeverExpires is true &&
                user.PasswordNotRequired is false &&
                user.UserCannotChangePassword is true;
            if (unmodified) { return false; }
        }
        user.Enabled = true;
        user.Description = settings.UserDescription;
        user.DisplayName = externalUser.UserName;
        user.PasswordNeverExpires = true;
        user.PasswordNotRequired = false;
        user.UserCannotChangePassword = true;
        return true;
    }

    public IEnumerable<UserPrincipal> EnumerateSyncedUsers()
    {
        using PrincipalContext context = new(ContextType.Machine);
        using GroupPrincipal group = settings.GetSyncGroup(context);
        using PrincipalSearchResult<Principal> members = group.GetMembers();
        foreach (UserPrincipal user in members.OfType<UserPrincipal>())
        {
            using (user)
            {
                yield return user;
            }
        }
    }

    public Result UpsertUser(string userName, ExternalUser externalUser)
    {
        if (!UserLocks.TryAdd(userName, Unit.Instance)) { return "Concurrent user request detected."; }
        try
        {
            logger.LogTrace("Upserting Windows user '{User}'...", userName);
            string password = RandomNumberGenerator.GetString(settings.PasswordChars, settings.PasswordLength);
            using PrincipalContext context = new(ContextType.Machine);
            using GroupPrincipal syncedUsersGroup = settings.GetSyncGroup(context);
            using GroupPrincipal rdpUsersGroup = GroupPrincipal.FindByIdentity(context, IdentityType.Sid, BuiltinRemoteDesktopUsersSid.Value);
            using UserPrincipal existingUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, userName);
            if (existingUser is null)
            {
                logger.LogTrace("Creating Windows user '{User}'...", userName);
                using UserPrincipal newUser = new(context, samAccountName: userName, password: password, enabled: true);
                _ = UpdateUserProperties(newUser, externalUser, checkIfNeeded: false);
                newUser.Save();
                try
                {
                    syncedUsersGroup.Members.Add(newUser);
                    syncedUsersGroup.Save();
                    rdpUsersGroup.Members.Add(newUser);
                    rdpUsersGroup.Save();
                }
                catch
                {
                    try { newUser.Delete(); }
                    catch (Exception ex) { logger.LogError(ex, "Failed to rollback Windows user '{User}'.", userName); }
                    throw;
                }
                logger.LogInformation("Windows user '{User}' created.", userName);
            }
            else if (existingUser.IsMemberOf(syncedUsersGroup))
            {
                logger.LogTrace("Updating existing Windows user '{User}'...", userName);
                existingUser.EnsureNotAdministrator();
                existingUser.SetPassword(password);
                bool updated = UpdateUserProperties(existingUser, externalUser, checkIfNeeded: true);
                existingUser.Save();
                if (!existingUser.IsMemberOf(rdpUsersGroup))
                {
                    rdpUsersGroup.Members.Add(existingUser);
                    rdpUsersGroup.Save();
                    updated = true;
                }
                if (updated) { logger.LogInformation("Windows user '{User}' updated.", userName); }
                else { logger.LogTrace("Windows user '{User}' already up-to-date.", userName); }
                sessions.DisconnectForUser(existingUser, wait: false);
            }
            else
            {
                throw new PrincipalOperationException("Not allowed for unsynced users.");
            }
            Credential credential = new() { UserName = userName, Password = password };
            knownFolders.RedirectForUser(credential, externalUser.KnownFolders);
            return credential;
        }
        catch (PrincipalException ex)
        {
            logger.LogWarning(ex, "Setup Windows account for user '{User}' failed.", userName);
            return "Cannot setup Windows account.";
        }
        finally
        {
            UserLocks.Remove(userName, out _);
        }
    }
}
