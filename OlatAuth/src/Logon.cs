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

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace AufBauWerk.Vivendi.OlatAuth;

[ApiController]
public class LogonController(IOptions<Settings> settings, OpenOlatClient olat, DatabaseClient db) : ControllerBase
{
    private async Task<byte[]?> CheckPortraitAsync(byte[] data, CancellationToken cancellationToken)
    {
        try
        {
            MemoryStream inStream = new(data);
            using Image image = await Image.LoadAsync(inStream, cancellationToken);
            if (image.Metadata.DecodedImageFormat == JpegFormat.Instance && image.Width <= settings.Value.MaxPortraitSize.Width && image.Height <= settings.Value.MaxPortraitSize.Height)
            {
                return data;
            }
            image.Mutate(op => op.Resize(new ResizeOptions()
            {
                Mode = ResizeMode.Max,
                Sampler = KnownResamplers.Bicubic,
                Size = settings.Value.MaxPortraitSize,
            }));
            MemoryStream outStream = new();
            await image.SaveAsJpegAsync(outStream, cancellationToken);
            return outStream.ToArray();
        }
        catch (ImageFormatException) { return null; }
        catch (ImageProcessingException) { return null; }
    }

    [HttpPost("/openolat/authenticate")]
    public async Task<IResult> PostAuthenticateAsync()
    {
        string? userName = Request.Form["username"];
        string? password = Request.Form["password"];
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            return Results.BadRequest();
        }
        if (await db.LookupUserAsync(userName, HttpContext.RequestAborted) is not { } dbUser)
        {
            return Results.Unauthorized();
        }
        if (dbUser.Password != password)
        {
            return Results.Unauthorized();
        }
        if (await olat.GetUserAsync(dbUser.ExternalId, HttpContext.RequestAborted) is not { } olatUser)
        {
            return Results.Unauthorized();
        }
        OpenOlatUser updatedUser = olatUser with
        {
            FirstName = dbUser.FirstName,
            LastName = dbUser.LastName,
            EmailAddress = dbUser.EmailAddress,
        };
        if (olatUser != updatedUser)
        {
            await olat.PostUserAsync(updatedUser, HttpContext.RequestAborted);
        }
        if (dbUser.Portrait is null || await CheckPortraitAsync(dbUser.Portrait, HttpContext.RequestAborted) is not { } portrait)
        {
            await olat.DeletePortraitAsync(olatUser.IdentityKey, HttpContext.RequestAborted);
        }
        else
        {
            await olat.PostPortraitAsync(olatUser.IdentityKey, portrait, HttpContext.RequestAborted);
        }
        return Results.Ok(new { success = true });
    }
}
