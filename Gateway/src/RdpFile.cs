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

namespace AufBauWerk.Vivendi.Gateway;

public class RdpFile(ILogger<RdpFile> logger)
{
    private sealed record CacheEntry((DateTime, int) Signature, byte[] Content);

    private readonly string path = Path.Combine(AppContext.BaseDirectory, "vivendi.rdp");
    private CacheEntry? cacheEntry = null;

    public async Task<byte[]> GetContentAsync(CancellationToken cancellationToken)
    {
        // NOTE: This might be run in parallel, and the file might be read in parallel.
        //       But it is write-locked, so it cannot be modified while reading.
        using FileStream stream = new(path, new FileStreamOptions()
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous
        });
        int size = checked((int)stream.Length);
        if (size is 0) { throw new InvalidDataException("RDP file is empty."); }
        if (1024 * 1024 < size) { throw new InvalidDataException("RDP file is too big."); }
        (DateTime, int) signature = (File.GetLastWriteTimeUtc(stream.SafeFileHandle), size);
        if (cacheEntry is { } cachedEntry && cachedEntry.Signature == signature) { return cachedEntry.Content; }
        byte[] content = new byte[size];
        await stream.ReadExactlyAsync(content, cancellationToken);
        cacheEntry = new(signature, content);
        logger.LogInformation("Cached RDP file of {Length} bytes.", content.Length);
        return content;
    }
}
