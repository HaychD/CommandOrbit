using System.Reflection;
using CommandOrbit.Sdk;

namespace CommandOrbit.Core;

public static class FeatureRunner
{
    public static Task<Exception?> RunAsync(LoadedFeature loaded, OrbitContext ctx, string name)
    {
        var tcs = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            Exception? error = null;

            try
            {
                var feature = (IOrbitFeature)Activator.CreateInstance(loaded.Type)!;
                feature.Run(ctx);
            }
            catch(TargetInvocationException tie) when(tie.InnerException is not null)
            {
                error = tie.InnerException;
            }
            catch(Exception ex)
            {
                error = ex;
            }
            finally
            {
                loaded.Dispose();
            }

            tcs.SetResult(error);
        }, maxStackSize: 256 * 1024)
        {
            IsBackground = true,
            Name = $"Feature: {name}",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
