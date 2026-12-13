# Ecng MVVM source generator

Generate observable properties and commands at build time for view models based on Ecng.ComponentModel. Reference the runtime package alongside this generator.

```shell
dotnet add package Ecng.ComponentModel.Generator
```

## Expose a field as an observable property

Declare a partial class and mark the backing field with `ObservableProperty`.

```csharp
using Ecng.ComponentModel;

public partial class QuoteViewModel : NotifiableObject
{
    [ObservableProperty]
    private decimal _price;
}
```

Bind the view to the generated `Price` property. Use `RelayCommand` on a method to expose an action and `NotifyPropertyChangedFor` for a dependent property.

[Source](https://github.com/StockSharp/Ecng/tree/master/ComponentModel.Generator) · [Ecng.ComponentModel](https://www.nuget.org/packages/Ecng.ComponentModel)
