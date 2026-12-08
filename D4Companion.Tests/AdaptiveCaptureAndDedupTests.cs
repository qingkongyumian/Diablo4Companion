using D4Companion.Helpers;
using System.Drawing;

namespace D4Companion.Tests
{
    public class AdaptiveCaptureAndDedupTests
    {
        [Test]
        public void AdaptivePolicyBacksOffWhenIdleAndSnapsBackOnMouseOrFrameChange()
        {
            var policy = new AdaptiveCapturePolicy(mouseDeadzonePixels: 3, idleMaxDelayMs: 260, controllerIdleMaxDelayMs: 140);

            // Base delay for initial frames
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(50));

            // 4 idle frames -> step 1 (100ms)
            for (int i = 0; i < 4; i++) policy.NotifyFrameActivity(frameChanged: false);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(100));

            // 8 idle frames -> step 2 (200ms)
            for (int i = 0; i < 4; i++) policy.NotifyFrameActivity(frameChanged: false);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(200));

            // 14+ idle frames -> capped at 260ms (mouse) or 140ms (controller)
            for (int i = 0; i < 6; i++) policy.NotifyFrameActivity(frameChanged: false);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(260));
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: true, isAdaptiveEnabled: true), Is.EqualTo(140));

            // Disabled adaptive mode always returns base delay
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: false), Is.EqualTo(50));

            // Tiny mouse jitter within deadzone does not wake up
            Assert.That(policy.NotifyMouseMoved(100, 100), Is.False);
            for (int i = 0; i < 14; i++) policy.NotifyFrameActivity(frameChanged: false);
            Assert.That(policy.NotifyMouseMoved(101, 101), Is.False);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(260));

            // Meaningful mouse movement snaps back immediately to 50ms
            Assert.That(policy.NotifyMouseMoved(104, 101), Is.True);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(50));

            // Window change also resets backoff
            for (int i = 0; i < 14; i++) policy.NotifyFrameActivity(frameChanged: false);
            Assert.That(policy.NotifyWindowChanged((nint)0x1234, 0, 0, 1920, 1080), Is.True);
            Assert.That(policy.ComputeNextDelayMs(50, isControllerMode: false, isAdaptiveEnabled: true), Is.EqualTo(50));
        }

        [Test]
        public void FrameFingerprintMatchesIdenticalAndSlightNoiseButRejectsContentChange()
        {
            const int width = 128;
            const int height = 128;
            const int bpp = 4;
            int stride = width * bpp;

            byte[] frameA = CreateGradientBuffer(width, height, bpp, accentValue: 40);
            byte[] frameNoisy = CreateGradientBuffer(width, height, bpp, accentValue: 41); // ±1 noise
            byte[] frameChanged = CreateGradientBuffer(width, height, bpp, accentValue: 220); // distinct text/affix band

            var roi = new Rectangle(0, 0, width, height);
            var fpA = FrameFingerprint.ComputeFromPixelBuffer(frameA, stride, bpp, width, height, roi);
            var fpNoisy = FrameFingerprint.ComputeFromPixelBuffer(frameNoisy, stride, bpp, width, height, roi);
            var fpChanged = FrameFingerprint.ComputeFromPixelBuffer(frameChanged, stride, bpp, width, height, roi);

            Assert.Multiple(() =>
            {
                Assert.That(fpA, Is.Not.Null);
                Assert.That(fpNoisy, Is.Not.Null);
                Assert.That(fpChanged, Is.Not.Null);
                Assert.That(fpA!.IsSimilarTo(fpA), Is.True);
                Assert.That(fpA.IsSimilarTo(fpNoisy), Is.True);
                Assert.That(fpA.IsSimilarTo(fpChanged), Is.False);
            });
        }

        private static byte[] CreateGradientBuffer(int width, int height, int bpp, byte accentValue)
        {
            var buffer = new byte[width * height * bpp];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = (y * width + x) * bpp;
                    byte baseLum = (byte)((x * 2) % 256);
                    bool inTextBand = y >= 32 && y <= 96 && x >= 16 && x <= 112;
                    byte v = inTextBand ? accentValue : baseLum;
                    buffer[idx] = v;
                    buffer[idx + 1] = v;
                    buffer[idx + 2] = v;
                    if (bpp == 4) buffer[idx + 3] = 255;
                }
            }
            return buffer;
        }
    }
}
