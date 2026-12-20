using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>What a consumer builds from the served sets (<see cref="DynamicRuntime.ServedSets"/>), built again once they changed.</summary>
internal sealed class ServedSets<T>(DynamicRuntime runtime, Func<IEnumerable<DynamicSetRegistration>, T> build)
{
    private volatile Tuple<object, T>? _built;

    public T Value
    {
        get
        {
            var served = runtime.ServedSets;
            var built = _built;
            if (built is null || !ReferenceEquals(built.Item1, served))
            {
                _built = built = Tuple.Create<object, T>(served, build(served.Values));
            }

            return built.Item2;
        }
    }
}
