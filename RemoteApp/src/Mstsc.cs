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

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace AufBauWerk.Vivendi.RemoteApp;

[Guid("6B7F33AC-D91D-4563-BF36-0ACCB24E66FB")]
internal static partial class Mstsc
{
    [GeneratedComInterface]
    [Guid("A0B2DD9A-7F53-4E65-8547-851952EC8C96")]
    internal partial interface IMsRdpSessionManager
    {
        void StartRemoteApplication([MarshalUsing(typeof(Win32.BStrSafeArrayMarshaller))] string[] psaCreds, [MarshalUsing(typeof(Win32.BStrSafeArrayMarshaller))] string[] psaParams, int lFlags);
        void GetProcessId(out int pulProcessId);
    }

    private enum CLSCTX { LOCAL_SERVER = 0x4 }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint unknownOuter, CLSCTX context, in Guid interfaceId, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMsRdpSessionManager>))] out IMsRdpSessionManager ptr);

    public static async Task<int> StartRemoteAppAsync(string userName, string password, byte[] rdpFileContent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string rdpFileName = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(rdpFileName, rdpFileContent, cancellationToken);
            Marshal.ThrowExceptionForHR(CoCreateInstance(typeof(Mstsc).GUID, 0, CLSCTX.LOCAL_SERVER, typeof(IMsRdpSessionManager).GUID, out IMsRdpSessionManager manager));
            try
            {
                // NOTE: Last chance to cancel, once started, we are committed to run.
                cancellationToken.ThrowIfCancellationRequested();
                manager.StartRemoteApplication([userName, password], [rdpFileName], 0);
                manager.GetProcessId(out int processId);
                return processId;
            }
            finally
            {
                ((ComObject)(object)manager).FinalRelease();
            }
        }
        finally
        {
            try { File.Delete(rdpFileName); }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
        }
    }
}
