using BPlus.LiveMap.Core;
using Xunit;

public class UnitsSelectionTests
{
    [Theory]
    [InlineData(true, false, true, true, 6, true)]
    [InlineData(true, false, true, true, 0, false)]
    [InlineData(true, false, true, true, 2, false)]
    [InlineData(true, false, true, false, 6, false)]
    [InlineData(false, false, true, true, 0, true)]
    [InlineData(true, false, false, false, 6, true)]
    [InlineData(false, true, false, false, 2, true)]
    [InlineData(false, true, false, false, 6, false)]
    [InlineData(true, true, false, true, 6, false)]
    [InlineData(false, true, true, true, 2, false)]
    [InlineData(false, false, false, true, 0, false)]
    public void SelectionPreservesCopyAndConfirmationGates(bool labels, bool copy, bool ambient, bool civil, int source, bool allowed)
      => Assert.Equal(allowed, UnitsSelection.Allowed(labels, copy, ambient, civil, source));
}
