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
using NUnit.Framework;
using Vocaluxe.Base;
using Vocaluxe.Lib.Sound.Record;
using VocaluxeLib.Xml;

namespace Tests.Sound
{
    public class CMicAssignmentsTest
    {
        private static CRecordDevice _Usb(string serial, int card, int index)
        {
            return CRecordDevice.FromPortAudio(index, $"USBMIC Serial# {serial}: Audio (hw:{card},0)", 2);
        }

        private static CConfig.SConfigRecord _FourPlayers()
        {
            var a = _Usb("0123", 2, 3);
            var b = _Usb("0456", 3, 4);
            return new CConfig.SConfigRecord
            {
                MicConfig = [new SMicConfig(a, 2), new SMicConfig(a, 1), new SMicConfig(b, 1), new SMicConfig(b, 2), new SMicConfig(0), new SMicConfig(0)]
            };
        }

        [Test]
        public void RestoresFourPlayersAfterUnplugAndReorderedCards()
        {
            var record = _FourPlayers();
            var xml = new CXmlSerializer(true);
            var before = xml.Serialize(record);
            var other = CRecordDevice.FromPortAudio(3, "USB Microphone", 2);
            foreach (var devices in new[] { Array.Empty<CRecordDevice>(), new[] { other }, new[] { other, _Usb("0456", 2, 8) } })
            {
                Assert.That(CMicAssignments.AutoAssign(devices, record), Is.False);
                CMicAssignments.Restore(devices, record.MicConfig);
                Assert.That(other.PlayerChannel, Is.EqualTo(new[] { 0, 0 }));
                Assert.That(CMicAssignments.Missing(devices, record.MicConfig), Has.Count.EqualTo(devices.Length == 2 ? 1 : 2));
                Assert.That(CMicAssignments.SaveChanges(devices, ref record), Is.False);
                Assert.That(xml.Serialize(record), Is.EqualTo(before));
            }

            var loaded = new CXmlDeserializer().DeserializeString<CConfig.SConfigRecord>(before);
            var a = _Usb("0123", 3, 8);
            var b = _Usb("0456", 2, 3);
            CMicAssignments.Restore([b, a], loaded.MicConfig);
            Assert.That(a.PlayerChannel, Is.EqualTo(new[] { 2, 1 }));
            Assert.That(b.PlayerChannel, Is.EqualTo(new[] { 3, 4 }));
            Assert.That(CMicAssignments.Missing([b, a], loaded.MicConfig), Is.Empty);
        }

        [Test]
        public void ReadsLegacyIndicesWithoutRewritingOrMixingSubdevices()
        {
            const string name = "USBMIC Serial# 0123: Audio (hw:2,0)";
            var legacy = new SMicConfig { DeviceName = name, DeviceDriver = name + "3", Channel = 2 };
            var current = _Usb("0123", 5, 6);
            var otherPcm = CRecordDevice.FromPortAudio(7, "USBMIC Serial# 0123: Audio (hw:5,1)", 2);
            var record = new CConfig.SConfigRecord { MicConfig = [legacy, new SMicConfig(current, 1)] };
            // Old files don't have the flag for manually disabled microphones.
            var xml = new CXmlSerializer().Serialize(record);
            Assert.That(xml, Does.Not.Contain("MicsManuallyConfigured"));
            record = new CXmlDeserializer().DeserializeString<CConfig.SConfigRecord>(xml);
            Assert.That(CMicAssignments.AutoAssign([otherPcm], record), Is.False);
            CMicAssignments.Restore([current, otherPcm], record.MicConfig);
            Assert.That(current.PlayerChannel, Is.EqualTo(new[] { 2, 1 }));
            Assert.That(otherPcm.PlayerChannel, Is.EqualTo(new[] { 0, 0 }));
            Assert.That(CMicAssignments.SaveChanges([current, otherPcm], ref record), Is.False);
            Assert.That(record.MicConfig[0], Is.EqualTo(legacy));
            Assert.That(CMicAssignments.Missing([], record.MicConfig), Has.Count.EqualTo(1));
        }

        [Test]
        public void EditingOneAdapterPreservesTheOtherUntilExplicitReassignment()
        {
            var record = _FourPlayers();
            var a = _Usb("0123", 2, 3);
            var b = _Usb("0456", 3, 4);
            CMicAssignments.Restore([a], record.MicConfig);
            a.PlayerChannel[0] = 0;
            Assert.That(CMicAssignments.SaveChanges([a], ref record), Is.True);
            Assert.That(record.MicConfig[1].Channel, Is.Zero);
            Assert.That(record.MicConfig[2], Is.EqualTo(new SMicConfig(b, 1)));
            Assert.That(record.MicConfig[3], Is.EqualTo(new SMicConfig(b, 2)));

            a.PlayerChannel[0] = 3;
            Assert.That(CMicAssignments.SaveChanges([a], ref record), Is.True);
            CMicAssignments.Restore([a, b], record.MicConfig);
            Assert.That(a.PlayerChannel, Is.EqualTo(new[] { 3, 1 }));
            Assert.That(b.PlayerChannel, Is.EqualTo(new[] { 0, 4 }));
        }

        [Test]
        public void AutoAssignsOnlyOnFirstUseAndRemembersExplicitOff()
        {
            var record = new CConfig.SConfigRecord { MicConfig = new SMicConfig[6] };
            var mic = _Usb("0123", 2, 3);
            Assert.That(CMicAssignments.AutoAssign([], record), Is.False);
            Assert.That(CMicAssignments.AutoAssign([mic], record), Is.True);
            CMicAssignments.Restore([mic], record.MicConfig);
            Assert.That(mic.PlayerChannel, Is.EqualTo(new[] { 1, 2 }));
            Array.Clear(mic.PlayerChannel);
            Assert.That(CMicAssignments.SaveChanges([mic], ref record), Is.True);
            var xml = new CXmlSerializer(true).Serialize(record);
            var loaded = new CXmlDeserializer().DeserializeString<CConfig.SConfigRecord>(xml);
            Assert.That(CMicAssignments.AutoAssign([mic], loaded), Is.False);
        }

        [Test]
        public void DoesNotGuessBetweenIdenticallyNamedInputsWithoutSerial()
        {
            var first = CRecordDevice.FromPortAudio(1, "Microphone", 1);
            var second = CRecordDevice.FromPortAudio(2, "Microphone", 1);
            CMicAssignments.Restore([first, second], [new SMicConfig(second, 1)]);
            Assert.That(first.PlayerChannel[0], Is.Zero);
            Assert.That(second.PlayerChannel[0], Is.EqualTo(1));
        }
    }
}
