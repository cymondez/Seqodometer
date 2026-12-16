using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Seqodometer;

/// <summary>驗證靜態程式碼層（D 層）預設發號機定義的 Options 檢核器。</summary>
public sealed class SeqodometerOptionsValidator : IValidateOptions<SeqodometerConfigurationOptions>
{
    private readonly SerialValueSourceRegistrationCollection _sourceRegistrations;

    /// <summary>由 DI 容器建構設定驗證器實例。</summary>
    [ActivatorUtilitiesConstructor]
    public SeqodometerOptionsValidator(IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        _sourceRegistrations = serviceProvider.GetRequiredService<SerialValueSourceRegistrationCollection>();
    }

    internal SeqodometerOptionsValidator(SerialValueSourceRegistrationCollection sourceRegistrations)
    {
        _sourceRegistrations = sourceRegistrations;
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SeqodometerConfigurationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var formatter = new EmbeddedSerialMessageFormatter();
        var failures = new List<string>();

        foreach (var def in options.CodeDefaults.Values)
        {
            var errors = SerialDefinitionValidator.Validate(def, _sourceRegistrations.Contains);
            if (errors.Count > 0)
            {
                failures.AddRange(errors.Select(formatter.Format));
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class SerialValueSourceRegistrationCollection
{
    private readonly List<Action<IServiceProvider, SerialValueSourceRegistry>> _builders = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);

    public void Register(string name, Action<IServiceProvider, SerialValueSourceRegistry> apply)
    {
        _names.Add(name);
        _builders.Add(apply);
    }

    public bool Contains(string name) => _names.Contains(name);

    public SerialValueSourceRegistry CreateScopedRegistry(IServiceProvider scopedProvider)
    {
        var registry = new SerialValueSourceRegistry();
        foreach (var apply in _builders)
        {
            apply(scopedProvider, registry);
        }

        return registry;
    }
}
