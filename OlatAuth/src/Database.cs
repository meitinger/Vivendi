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

using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using System.Data;
using System.Net.Mail;
using System.Runtime.CompilerServices;

namespace AufBauWerk.Vivendi.OlatAuth;

public record DatabaseUser
{
    public DatabaseUser(SqlDataReader reader)
    {
        ExternalId = Get<string>(nameof(ExternalId));
        UserName = Get<string>(nameof(UserName));
        Password = GetOpt<string>(nameof(Password));
        FirstName = Get<string>(nameof(FirstName));
        LastName = Get<string>(nameof(LastName));
        ActualEmailAddress = GetOpt<string>(nameof(ActualEmailAddress));
        FallbackEmailAddress = Get<string>(nameof(FallbackEmailAddress));
        Portrait = GetOpt<byte[]>(nameof(Portrait));

        T Get<T>(string name) where T : notnull => (T)reader[name];
        T? GetOpt<T>(string name) where T : class
        {
            object value = reader[name];
            return value == DBNull.Value ? null : (T)value;
        }
    }

    public string ExternalId { get; }
    public string UserName { get; }
    public string? Password { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public string EmailAddress => MailAddress.TryCreate(ActualEmailAddress, out MailAddress? parsed) ? parsed.Address : FallbackEmailAddress;
    public string? ActualEmailAddress { get; }
    public string FallbackEmailAddress { get; }
    public byte[]? Portrait { get; }
}

public class DatabaseClient(IOptions<Settings> settings)
{
    public async IAsyncEnumerable<DatabaseUser> GetUsersAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using SqlConnection connection = new(settings.Value.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        using SqlCommand command = new(settings.Value.CommandText, connection);
        command.Parameters.AddWithValue("@UserName", DBNull.Value);
        using SqlDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SingleResult, cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            yield return new(reader);
        }
    }

    public async Task<DatabaseUser?> LookupUserAsync(string userName, CancellationToken cancellationToken)
    {
        using SqlConnection connection = new(settings.Value.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        using SqlCommand command = new(settings.Value.CommandText, connection);
        command.Parameters.AddWithValue("@UserName", userName);
        using SqlDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow, cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) { return null; }
        return new(reader);
    }
}
