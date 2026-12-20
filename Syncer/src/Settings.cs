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
using System.Runtime.CompilerServices;
using System.Security.Principal;

namespace AufBauWerk.Vivendi.Syncer;

internal class Settings(IConfiguration configuration)
{
    private T Get<T>(T? defaultValue = default, [CallerMemberName] string name = "") where T : notnull => configuration.GetRequiredSection("Syncer").GetValue(name, defaultValue) ?? throw new InvalidOperationException($"Setting '{name}' is missing.");

    private T GetConstrained<T>(T? defaultValue = null, T? minValue = null, T? maxValue = null, [CallerMemberName] string name = "") where T : struct, IComparable<T>
    {
        T value = Get<T>(defaultValue ?? default, name);
        if (minValue is { } min && value.CompareTo(min) < 0) { throw new InvalidOperationException($"Setting {name} must be at least {min}."); }
        if (maxValue is { } max && max.CompareTo(value) < 0) { throw new InvalidOperationException($"Setting {name} must be at most {max}."); }
        return value;
    }

    public TimeSpan CleanupInterval => GetConstrained<TimeSpan>(TimeSpan.FromHours(1), minValue: TimeSpan.FromSeconds(1));
    public string ConnectionString => Get<string>();
    private string GatewayUser => Get<string>();
    public IdentityReference GatewayUserIdentity => UserAccounts.GetIdentity(GatewayUser);
    public int MaxConcurrency => GetConstrained<int>(4, minValue: 1, maxValue: 254);
    public string PasswordChars
    {
        get
        {
            const int minDistinctChars = 10;
            string value = Get("$()*+,-./0123456789?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[]_abcdefghijklmnopqrstuvwxyz{}~", nameof(PasswordChars));
            return minDistinctChars <= value.Distinct().Count()
                ? value
                : throw new InvalidOperationException($"Setting {nameof(PasswordChars)} must contain at least {minDistinctChars} distinct chars.");
        }
    }
    public int PasswordLength => GetConstrained<int>(25, minValue: 8);
    public string QueryString => Get<string>();
    public TimeSpan RetryInterval => GetConstrained<TimeSpan>(TimeSpan.FromMinutes(1), minValue: TimeSpan.FromSeconds(1));
    private string SyncGroup => Get<string>();
    public IdentityReference SyncGroupIdentity => UserAccounts.GetIdentity(SyncGroup);
    public string UserDescription => Get("");

    public GroupPrincipal GetSyncGroup(PrincipalContext context) => UserAccounts.GetGroupByNameOrSid(context, SyncGroup);
}
