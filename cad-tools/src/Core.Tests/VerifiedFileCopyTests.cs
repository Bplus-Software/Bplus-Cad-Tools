using System;
using System.IO;
using BPlus.LiveMap.Core;
using Xunit;

public sealed class VerifiedFileCopyTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bplus-test-" + Guid.NewGuid().ToString("N"));
    readonly string source;
    public VerifiedFileCopyTests()
    {
        Directory.CreateDirectory(dir);
        source = Path.Combine(dir, "Original.dwg");
        File.WriteAllText(source, "original bytes");
    }
    public void Dispose() => Directory.Delete(dir, true);

    [Fact] public void StagedSuccessLeavesSourceAndExistingResultUntouched()
    {
        string old = Path.Combine(dir, "Original_meters.dwg");
        File.WriteAllText(old, "previous result");
        string result = VerifiedFileCopy.Create(source, (scratch, draft) =>
        {
            Assert.NotEqual(source, scratch);
            Assert.Equal("original bytes", File.ReadAllText(scratch));
            File.WriteAllText(scratch, "changed scratch");
            File.WriteAllText(draft, "new result");
        }, () => Assert.Equal("original bytes", File.ReadAllText(source)));
        Assert.Equal(Path.Combine(dir, "Original_meters-2.dwg"), result);
        Assert.Equal("original bytes", File.ReadAllText(source));
        Assert.Equal("previous result", File.ReadAllText(old));
        Assert.Equal("new result", File.ReadAllText(result));
        Assert.Empty(Directory.GetDirectories(dir));
    }

    [Theory]
    [InlineData("transform")]
    [InlineData("metadata")]
    [InlineData("readback")]
    [InlineData("source dirty")]
    public void FailuresDoNotPublishOrWriteSource(string phase)
    {
        Assert.Throws<InvalidOperationException>(() => VerifiedFileCopy.Create(source, (scratch, draft) =>
        {
            if (phase == "transform") throw new InvalidOperationException(phase);
            File.WriteAllText(scratch, "geometry changed");
            if (phase == "metadata") throw new InvalidOperationException(phase);
            File.WriteAllText(draft, "draft is not verified yet");
            if (phase == "readback") throw new InvalidOperationException(phase);
        }, () => throw new InvalidOperationException(phase)));
        Assert.Equal("original bytes", File.ReadAllText(source));
        Assert.Single(Directory.GetFiles(dir));
        Assert.Empty(Directory.GetDirectories(dir));
    }

    [Fact] public void SourceChangeByAnotherWriterPreventsPublish()
    {
        Assert.Throws<IOException>(() => VerifiedFileCopy.Create(source, (_, result) => File.WriteAllText(result, "draft"), () => File.WriteAllText(source, "externally edited")));
        Assert.Equal("externally edited", File.ReadAllText(source));
        Assert.Single(Directory.GetFiles(dir));
        Assert.Empty(Directory.GetDirectories(dir));
    }

    [Fact] public void EmptyCallbackDoesNotPublish()
    {
        Assert.Throws<IOException>(() => VerifiedFileCopy.Create(source, (_, _) => { }, () => { }));
        Assert.Single(Directory.GetFiles(dir));
        Assert.Empty(Directory.GetDirectories(dir));
    }
}
