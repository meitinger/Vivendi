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

using AufBauWerk.Vivendi.OlatAuth;
using Microsoft.Extensions.Logging.Configuration;
using Microsoft.Extensions.Logging.EventLog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
LoggerProviderOptions.RegisterProviderOptions<EventLogSettings, EventLogLoggerProvider>(builder.Services);
builder.Services
    .Configure<Settings>(builder.Configuration.GetRequiredSection("OlatAuth"))
    .AddWindowsService(options => options.ServiceName = "VivendiOlatAuth")
    .AddSingleton<OpenOlatClient>()
    .AddSingleton<DatabaseClient>()
    .AddHostedService<StagingService>()
    .AddControllers();
WebApplication app = builder.Build();
app.MapControllers();
app.Run();
