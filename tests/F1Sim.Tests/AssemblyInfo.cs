using Xunit;

// Most suites measure exact per-thread heap deltas. Run them in isolation so
// concurrent test discovery and execution cannot perturb the measured loops.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
