#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

#nullable enable

using Avalonia;
using Avalonia.Platform;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;

namespace ShareX.HistoryLib;

/// <summary>Plays the start of a video with FFmpeg, looping, for the history preview while the pointer is over it.</summary>
internal static class VideoHoverPreview
{
    private const int Seconds = 5;
    private const int FramesPerSecond = 20;

    /// <summary>
    /// Passes each frame to <paramref name="showFrame"/>, which takes ownership of it, until
    /// <paramref name="isCurrent"/> returns false. Call it on the UI thread.
    /// </summary>
    public static async Task PlayAsync(string ffmpegPath, string filePath, PixelSize size, Func<bool> isCurrent,
        Action<AvaloniaBitmap> showFrame)
    {
        int frameLength = size.Width * size.Height * 4;
        byte[] buffer = GC.AllocateUninitializedArray<byte>(frameLength, pinned: true);
        IntPtr pixels = Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0);

        // Each pass plays the first few seconds; stop looping if a pass shows nothing, such as when FFmpeg can't read the file.
        bool showedFrame = true;
        while (showedFrame && isCurrent())
        {
            showedFrame = false;
            using Process process = StartFFmpeg(ffmpegPath, filePath, size);
            try
            {
                Stream output = process.StandardOutput.BaseStream;
                while (isCurrent() && await output.ReadAtLeastAsync(buffer, frameLength, throwOnEndOfStream: false) == frameLength)
                {
                    if (!isCurrent()) break;
                    showFrame(new AvaloniaBitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, pixels, size, new Vector(96, 96),
                        size.Width * 4));
                    showedFrame = true;
                }
            }
            finally
            {
                if (!process.HasExited) process.Kill();
            }
        }
    }

    private static Process StartFFmpeg(string ffmpegPath, string filePath, PixelSize size)
    {
        ProcessStartInfo startInfo = new(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };

        // -re reads the video at its normal speed, so frames arrive at the pace they should be shown.
        foreach (string argument in new[]
        {
            "-hide_banner", "-loglevel", "quiet", "-nostdin", "-re", "-t", Seconds.ToString(), "-i", filePath,
            "-an", "-sn", "-vf", $"fps={FramesPerSecond},scale={size.Width}:{size.Height}",
            "-pix_fmt", "bgra", "-f", "rawvideo", "pipe:1"
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        return Process.Start(startInfo) ?? throw new InvalidOperationException("FFmpeg did not start.");
    }
}
