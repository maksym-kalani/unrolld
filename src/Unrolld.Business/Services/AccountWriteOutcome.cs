using System.Runtime.ExceptionServices;

namespace Unrolld.Business.Services;

public sealed class AccountWriteOutcome<T>
{
    private readonly T? _value;
    private readonly Exception? _failure;

    public AccountWriteOutcome(T? value, Exception? failure = null)
    {
        _value = value;
        _failure = failure;
    }

    public T GetValue()
    {
        if (_failure is not null)
            ExceptionDispatchInfo.Capture(_failure).Throw();
        return _value!;
    }
}
