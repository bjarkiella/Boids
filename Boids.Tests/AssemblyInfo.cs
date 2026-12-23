using Xunit;

// Game state lives in statics (Constants, Time, the Utils random stream, Invariants.Strict), so tests run one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
