using FmManagerRp.Adapter.UI;
using Xunit;

namespace FmManagerRp.Tests.Adapter.UI;

public sealed class FmUiTests
{
    [Fact]
    public void SetText_LabelWithTextProperty_SetsText()
    {
        var label = new LabelLike { text = "before" };

        FmUi.SetText(label, "after");

        Assert.Equal("after", label.text);
    }

    [Fact]
    public void SetText_ElementWithSetValueWithoutNotify_UsesNotifyFreeSetter()
    {
        var field = new FieldWithNotifyFreeSetter { value = "before" };

        FmUi.SetText(field, "after");

        Assert.Equal("after", field.value);
        Assert.Equal(1, field.SetWithoutNotifyCount);
    }

    [Fact]
    public void SetText_ElementWithValueProperty_FallsBackToValue()
    {
        var field = new ValueField { value = "before" };

        FmUi.SetText(field, "after");

        Assert.Equal("after", field.value);
    }

    private sealed class LabelLike
    {
        public string text { get; set; } = string.Empty;
    }

    private sealed class FieldWithNotifyFreeSetter
    {
        public string value { get; set; } = string.Empty;

        public int SetWithoutNotifyCount { get; private set; }

        public void SetValueWithoutNotify(string next)
        {
            value = next;
            SetWithoutNotifyCount++;
        }
    }

    private sealed class ValueField
    {
        public string value { get; set; } = string.Empty;
    }
}
