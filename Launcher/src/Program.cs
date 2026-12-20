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

using AufBauWerk.Vivendi.Launcher;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

const int MaxMessageSize = 64 * 1024;
const int BackendTimeout = 5000; // msec
const int VivendiTimeout = 25000; // msec

try
{
    int sessionId = Process.GetCurrentProcess().SessionId;
    // NOTE: We let the runtime dispose the processes as we exit soon.
    IEnumerable<Process> existingProcesses = Process.GetProcessesByName("Vivendi").Where(process => process.SessionId == sessionId);
    if (Win32.IsControlKeyPressed())
    {
        // pressing CTRL kills hung instances
        foreach (Process process in existingProcesses)
        {
            process.Kill();
        }
    }
    else if (existingProcesses.FirstOrDefault() is Process existingProcess)
    {
        // we don't launch if already running
        existingProcess.SetForeground();
        return;
    }
    string? path = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Connext\Vivendi", "Path", null) as string;
    // NOTE: Since launching Vivendi takes a long time, we do it before contacting the backend.
    using Process vivendi = Process.Start(Path.Combine(path ?? AppContext.BaseDirectory, "Vivendi.exe"));
    try
    {
        using NamedPipeClientStream stream = new(".", "VivendiLauncher", PipeAccessRights.ReadData | PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None);
        using CancellationTokenSource ctsStream = new(millisecondsDelay: BackendTimeout);
        Result result;
        try
        {
            await stream.ConnectAsync(ctsStream.Token);
            stream.ReadMode = PipeTransmissionMode.Message;
            result = await ReadMessageAsync(stream, SerializerContext.Default.Result, ctsStream.Token);
        }
        catch (OperationCanceledException) when (ctsStream.IsCancellationRequested) { throw new TimeoutException(); }
        if (result.Error is not null) throw new Exception(result.Error);
        if (result.Credential is null) throw new UnauthorizedAccessException();

        using CancellationTokenSource ctsVivendi = new(millisecondsDelay: VivendiTimeout);
        Vivendi.LoginControls controls;
        try { controls = await vivendi.GetLoginControlsAsync(ctsVivendi.Token); }
        catch (OperationCanceledException) when (ctsVivendi.IsCancellationRequested) { throw new TimeoutException(); }
        controls.UserNameEdit.Text = result.Credential.UserName;
        controls.PasswordEdit.Text = result.Credential.Password;
        controls.OkButton.Click();
    }
    catch
    {
        // don't leave unauthenticated instances open
        try { vivendi.Kill(); }
        catch (Exception ex) { Console.Error.WriteLine(ex); }
        throw;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    Win32.ShowError(ex.Message);
    Environment.ExitCode = ex.HResult;
}


static async Task<T> ReadMessageAsync<T>(PipeStream stream, JsonTypeInfo<T> jsonTypeInfo, CancellationToken cancellationToken)
{
    using MemoryStream buffer = new();
    byte[] chunk = new byte[4096];
    do
    {
        int read = await stream.ReadAsync(chunk, cancellationToken);
        if (read is 0 || !stream.IsConnected) { throw new EndOfStreamException(); }
        long newSize = checked(buffer.Length + read);
        if (MaxMessageSize < newSize) { throw new InvalidDataException(); }
        buffer.Write(chunk, 0, read);
    }
    while (!stream.IsMessageComplete);
    return JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)), jsonTypeInfo) ?? throw new InvalidDataException();
}
