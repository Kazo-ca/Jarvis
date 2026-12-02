using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Tests.Unit.Kernel.PhoneLink;

/// <summary>The recording file of the phone (ADR 0029, section 3) and the 16-bit PCM of the link.</summary>
[TestFixture]
public sealed class PhoneWavTests
{
    [Test]
    public void A_WAV_written_by_the_phone_is_read_back_by_the_PC()
    {
        var samples = new[] { 0f, 0.5f, -0.5f, 1f, -1f };

        var file = PhoneWav.Write(PhonePcm.FromSamples(samples));

        Assert.That(file, Has.Length.EqualTo(PhoneWav.HeaderBytes + (samples.Length * 2)));
        Assert.That(PhoneWav.TryRead(file, out var read), Is.True);
        Assert.That(read, Is.EqualTo(samples).Within(1f / short.MaxValue));
    }

    [Test]
    public void Out_of_range_samples_are_clipped()
    {
        var pcm = PhonePcm.FromSamples([2f, -2f]);

        Assert.That(PhonePcm.ToSamples(pcm), Is.EqualTo(new[] { 1f, -1f }).Within(1f / short.MaxValue));
    }

    [Test]
    public void Anything_else_than_this_WAV_is_refused()
    {
        var file = PhoneWav.Write(PhonePcm.FromSamples([0.1f, 0.2f]));
        var stereo = (byte[])file.Clone();
        stereo[22] = 2;
        var otherRate = (byte[])file.Clone();
        BitConverter.GetBytes(44_100).CopyTo(otherRate, 24);
        var truncatedData = (byte[])file.Clone();
        BitConverter.GetBytes(1_000).CopyTo(truncatedData, 40);

        Assert.Multiple(() =>
        {
            Assert.That(PhoneWav.TryRead("ID3 not a wav at all, an mp3 maybe"u8.ToArray(), out _), Is.False);
            Assert.That(PhoneWav.TryRead(file.AsSpan(0, 20), out _), Is.False);
            Assert.That(PhoneWav.TryRead(stereo, out _), Is.False);
            Assert.That(PhoneWav.TryRead(otherRate, out _), Is.False);
            Assert.That(PhoneWav.TryRead(truncatedData, out _), Is.False);
        });
    }
}
