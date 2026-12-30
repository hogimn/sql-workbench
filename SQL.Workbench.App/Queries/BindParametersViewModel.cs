using System.Globalization;
using System.Collections.ObjectModel;
using SqlWorkbench.Mvvm;

namespace SqlWorkbench.Queries;

internal sealed class BindParametersViewModel : ViewModelBase
{
    private string error = "";

    public ObservableCollection<BindParameterInput> Parameters { get; }
    public string Target { get; }
    public string Error { get => error; private set => Set(ref error, value); }
    public IReadOnlyList<QueryParameter> Values { get; private set; } = [];
    public RelayCommand ConfirmCommand { get; }
    public event Action<bool>? CloseRequested;

    public BindParametersViewModel(IEnumerable<string> names, string target)
    {
        Parameters = new ObservableCollection<BindParameterInput>(names.Select(name => new BindParameterInput(name)));
        Target = target;
        ConfirmCommand = new RelayCommand(Confirm);
    }

    private void Confirm()
    {
        try
        {
            Values = [.. Parameters.Select(parameter => parameter.Build())];
            CloseRequested?.Invoke(true);
        }
        catch (InvalidOperationException exception)
        {
            Error = exception.Message;
        }
    }
}

internal sealed class BindParameterInput(string name)
{
    public static Array Types { get; } = Enum.GetValues<BindValueKind>();

    public string Name { get; } = name;
    public string Label => Name.StartsWith('@') ? Name : ":" + Name;
    public string Text { get; set; } = "";
    public bool IsNull { get; set; }
    public BindValueKind Kind { get; set; }

    public QueryParameter Build()
    {
        if (IsNull)
        {
            return new QueryParameter(Name, Kind, DBNull.Value);
        }

        object value = Kind switch
        {
            BindValueKind.Number => ParseNumber(),
            BindValueKind.Date => ParseDate(),
            _ => Text
        };
        return new QueryParameter(Name, Kind, value);
    }

    private decimal ParseNumber()
    {
        if (decimal.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number))
        {
            return number;
        }
        throw new InvalidOperationException($"{Label}: enter a number using a decimal point.");
    }

    private DateTime ParseDate()
    {
        if (DateTime.TryParseExact(Text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            return date;
        }
        throw new InvalidOperationException($"{Label}: enter a date as YYYY-MM-DD.");
    }
}
