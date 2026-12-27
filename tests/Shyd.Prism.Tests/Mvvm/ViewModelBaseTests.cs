using CommunityToolkit.Mvvm.ComponentModel;
using Shyd.Prism.Mvvm;
using System.Collections.Generic;
using System.ComponentModel;
using Xunit;

namespace Shyd.Prism.Tests.Mvvm;

/// <summary>
/// MVVM 基座（继承 CommunityToolkit ObservableObject）：确认包升级后 SetProperty、
/// [ObservableProperty] 源生成器与 NotifyPropertyChangedFor 等现有用法仍然正常。
/// </summary>
public partial class ViewModelBaseTests
{
    private sealed class ManualViewModel : ViewModelBase
    {
        private string _name = "a";

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public void RaiseExplicit() => OnPropertyChanged(nameof(Name));
    }

    private partial class GeneratedViewModel : ViewModelBase
    {
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(DisplayName))]
        private string _title = "init";

        public string DisplayName => "[" + Title + "]";
    }

    [Fact]
    public void SetProperty_RaisesChangingThenChanged_AndSkipsEqualValue()
    {
        var vm = new ManualViewModel();
        var events = new List<string>();
        vm.PropertyChanging += (_, e) => events.Add("Changing:" + e.PropertyName);
        vm.PropertyChanged += (_, e) => events.Add("Changed:" + e.PropertyName);

        vm.Name = "b";
        vm.Name = "b";

        Assert.Equal("b", vm.Name);
        Assert.Equal(new[] { "Changing:Name", "Changed:Name" }, events);
    }

    [Fact]
    public void OnPropertyChanged_WithExplicitArgs_RaisesEvent()
    {
        var vm = new ManualViewModel();
        PropertyChangedEventArgs? received = null;
        vm.PropertyChanged += (_, e) => received = e;

        vm.RaiseExplicit();

        Assert.NotNull(received);
        Assert.Equal(nameof(ManualViewModel.Name), received!.PropertyName);
    }

    [Fact]
    public void ObservablePropertyGenerator_StillWorksOnViewModelBase()
    {
        var vm = new GeneratedViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Title = "hello";

        Assert.Equal("hello", vm.Title);
        Assert.Equal("[hello]", vm.DisplayName);
        Assert.Contains(nameof(GeneratedViewModel.Title), changed);
        Assert.Contains(nameof(GeneratedViewModel.DisplayName), changed);
    }
}