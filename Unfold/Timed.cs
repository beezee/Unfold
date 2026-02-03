using System.Diagnostics;

namespace Unfold;

public interface WithTimeout<M>
where M : MonadIO<M>
{
  K<M, Option<A>> Run<A>(Func<K<M, A>> ma, TimeSpan timeout);

  public K<M, (TimeSpan Spent, Option<TimeSpan> Remaining, Option<A> Result)> RunTracked<A>(Func<K<M, A>> ma, TimeSpan timeout) => (
    from stopwatch in IO.lift(() => new Stopwatch())
    from _start in IO.lift(() => stopwatch.Start())
    from res in Run(ma, timeout)
    from _stop in IO.lift(() => stopwatch.Stop())
    select (stopwatch.Elapsed, timeout.Remaining(stopwatch.Elapsed), res));
}

public class TimedUnliftIO<M> : WithTimeout<M>
where M : MonadUnliftIO<M>
{
  K<M, Option<A>> WithTimeout<M>.Run<A>(Func<K<M, A>> ma, TimeSpan timeout) =>
    M.TimeoutIO(ma(), timeout).Map(Some).MapIO(x =>
      x.Catch(
        Predicate: e => e.Is(Errors.TimedOut) || e.Is(Errors.Cancelled),
        Fail: _ => IO.pure<Option<A>>(None)));
}

public class TimedHonorSystem<M> : WithTimeout<M>
where M : MonadIO<M>
{
  public K<M, Option<A>> Run<A>(Func<K<M, A>> ma, TimeSpan timeout) =>
    ma().Map(Some);
}

public static class WithTimeout
{
  public static WithTimeout<M> UnliftIO<M>()
  where M : MonadUnliftIO<M> => new TimedUnliftIO<M>();

  public static WithTimeout<M> HonorSystem<M>()
  where M : MonadIO<M> => new TimedHonorSystem<M>();
}

public static class ScheduleExtensions
{
  public static Option<TimeSpan> Remaining(this TimeSpan ts, TimeSpan spent) =>
    ts > spent ? Some(ts - spent) : None;

  public static (Option<X> Head, Iterable<X> Tail) Uncons<X>(this Iterable<X> xs) =>
    LanguageExt.Iterable.head(xs).Match(
      None: () => (None, xs),
      Some: h => (Some(h), xs.Tail)
    );

  public static (Option<TimeSpan> Head, Iterable<Duration> Tail) Pop(this Iterable<Duration> schedule) => (
    from durRest in Identity.Pure(schedule.Uncons())
    select (
      durRest.Item1.Map(
        x => TimeSpan.FromMilliseconds(x.Milliseconds)),
      durRest.Item2)
  ).As().Value;

  public static (Option<TimeSpan> Head, Iterable<Duration> Tail) Pop(this Schedule schedule) =>
    schedule.Run().Pop();
}