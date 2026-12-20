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
    private static readonly char[] DefaultPasswordChars = [.. Enumerable.Range(33, 94).Select(i => (char)(ushort)i)];

    private T Get<T>(T? defaultValue = default, [CallerMemberName] string name = "") where T : notnull => configuration.GetRequiredSection("Syncer").GetValue(name, defaultValue) ?? throw new InvalidOperationException(new ArgumentNullException(name).Message);

    private T GetConstrained<T>(T? defaultValue = null, T? minValue = null, T? maxValue = null, [CallerMemberName] string name = "") where T : struct, IComparable<T>
    {
        T value = Get<T>(defaultValue ?? default, name);
        return minValue is { } min && value.CompareTo(min) < 0 || maxValue is { } max && max.CompareTo(value) < 0
            ? throw new InvalidOperationException(new ArgumentOutOfRangeException(name).Message)
            : value;
    }

    private T[] GetConstrained<T>(T[]? defaultValue = null, int? minLength = null, int? maxLength = null, [CallerMemberName] string name = "")
    {
        T[] value = Get(defaultValue, name);
        return minLength is { } min && value.Length < min || maxLength is { } max && max < value.Length
            ? throw new InvalidOperationException(new ArgumentOutOfRangeException(name).Message)
            : value;
    }

    public TimeSpan CleanupInterval => GetConstrained<TimeSpan>(TimeSpan.FromHours(1), minValue: TimeSpan.FromSeconds(1));
    public string ConnectionString => Get<string>();
    private string GatewayUser => Get<string>();
    public IdentityReference GatewayUserIdentity => UserAccounts.GetIdentity(GatewayUser);
    public int MaxConcurrency => GetConstrained<int>(8, minValue: 1, maxValue: 254);
    public char[] PasswordChars => GetConstrained(DefaultPasswordChars, minLength: 10);
    public int PasswordLength => GetConstrained<int>(25, minValue: 8);
    public string QueryString => Get<string>();
    public TimeSpan RetryInterval => GetConstrained<TimeSpan>(TimeSpan.FromMinutes(1), minValue: TimeSpan.FromSeconds(1));
    private string SyncGroup => Get<string>();
    public IdentityReference SyncGroupIdentity => UserAccounts.GetIdentity(SyncGroup);
    public string UserDescription => Get("");

    public GroupPrincipal GetSyncGroup(PrincipalContext context) => UserAccounts.GetGroupByNameOrSid(context, SyncGroup);
}
