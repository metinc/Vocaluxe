using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Vocaluxe.Lib.Video.FFmpeg;

namespace Tests.Video
{
    [TestFixture]
    public class CFramebufferTest
    {
        [TestCase(25, 1920 * 1080 * 3 / 2, 16)]
        [TestCase(30000d / 1001, 1440 * 1080 * 3 / 2, 19)]
        [TestCase(60, 1920 * 1080 * 3 / 2, 21)]
        [TestCase(30, 3840 * 2160 * 4, 10)]
        [TestCase(0, 1, 10)]
        [TestCase(90000, 1, 37)]
        public void ReadAheadAccountsForFrameRateAndPixelStorage(double fps, int bytes, int slots)
        {
            Assert.That(new CFramebuffer(fps, bytes).Size, Is.EqualTo(slots));
        }

        [Test]
        public void FullQueueReusesReleasedSlotsInOrderAndCanBeClearedForSeek()
        {
            var queue = new CFramebuffer(30, 1);
            queue.Init();
            var pixel = Marshal.AllocHGlobal(1);
            try
            {
                void Write(int number)
                {
                    Marshal.WriteByte(pixel, (byte)number);
                    Assert.That(queue.Put(pixel, number / 30f), Is.True);
                    queue.SetWritten();
                }

                for (var i = 0; i < 18; i++)
                    Write(i);
                for (var i = 0; i < 40; i++)
                {
                    Assert.That(queue.IsFull(), Is.True);
                    Assert.That(queue.Put(pixel, 0), Is.False);
                    queue.ResetStack();
                    var frame = queue.Pop();
                    Assert.That(frame.Time, Is.EqualTo(i / 30f));
                    Assert.That(frame.Data[0], Is.EqualTo(i));
                    frame.SetRead();
                    Write(i + 18);
                }

                queue.Clear();
                Assert.That(queue.IsEmpty(), Is.True);
                Write(120);
                queue.ResetStack();
                Assert.That(queue.Pop().Time, Is.EqualTo(4f));
                Assert.That(queue.Pop(), Is.Null);
            }
            finally
            {
                Marshal.FreeHGlobal(pixel);
            }
        }
    }
}
