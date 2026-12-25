#region license
// This file is part of Vocaluxe.
//
// Vocaluxe is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// Vocaluxe is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with Vocaluxe. If not, see <http://www.gnu.org/licenses/>.
#endregion

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vocaluxe.Base;

namespace Vocaluxe.Lib.Sound.Record
{
    static class CMicAssignments
    {
        public static bool AutoAssign(IReadOnlyList<CRecordDevice> devices, CConfig.SConfigRecord record)
        {
            // A missing device is still configured. Also respect an explicit choice to turn all channels off.
            if (record.MicsManuallyConfigured || record.MicConfig.Any(m => m.Channel > 0))
            {
                return false;
            }

            var device = devices.FirstOrDefault(d => d.Channels >= 2 && Regex.IsMatch(d.Name, "Usb|Wireless", RegexOptions.IgnoreCase))
                         ?? devices.FirstOrDefault(d => d.Channels > 0 && Regex.IsMatch(d.Name, "Mic|Mik", RegexOptions.IgnoreCase));
            if (device == null)
            {
                return false;
            }

            for (var i = 0; i < Math.Min(2, Math.Min(device.Channels, record.MicConfig.Length)); i++)
            {
                record.MicConfig[i] = new SMicConfig(device, i + 1);
            }

            return true;
        }

        public static void Restore(IReadOnlyList<CRecordDevice> devices, SMicConfig[] saved)
        {
            foreach (var device in devices)
            {
                Array.Clear(device.PlayerChannel);
                for (var p = 0; p < saved.Length; p++)
                {
                    var mic = saved[p];
                    if (mic.Channel > 0 && mic.Channel <= device.Channels && device.Matches(mic))
                    {
                        device.PlayerChannel[mic.Channel - 1] = p + 1;
                    }
                }
            }
        }

        public static List<SMicConfig> Missing(IReadOnlyList<CRecordDevice> devices, SMicConfig[] saved)
        {
            return saved.Where(m => m.Channel > 0 && !devices.Any(d => d.Matches(m)))
                        .DistinctBy(m => m.DeviceKey).ToList();
        }

        // Merge edits into the saved configuration. Offline players keep their assignments
        // unless the user explicitly assigns them to another device.
        public static bool SaveChanges(IReadOnlyList<CRecordDevice> devices, ref CConfig.SConfigRecord record)
        {
            var saved = record.MicConfig;
            var changed = false;
            for (var p = 0; p < saved.Length; p++)
            {
                var mic = saved[p];
                var device = devices.FirstOrDefault(d => d.PlayerChannel.Contains(p + 1));
                if (device != null)
                {
                    var channel = Array.IndexOf(device.PlayerChannel, p + 1) + 1;
                    if (channel == mic.Channel && device.Matches(mic))
                    {
                        continue;
                    }

                    saved[p] = new SMicConfig(device, channel);
                }
                else if (mic.Channel > 0 && devices.Any(d => d.Matches(mic) && mic.Channel <= d.Channels))
                {
                    saved[p] = new SMicConfig(0);
                }
                else
                {
                    continue;
                }

                changed = true;
            }

            if (changed)
            {
                record.MicsManuallyConfigured = true;
            }

            return changed;
        }
    }
}
