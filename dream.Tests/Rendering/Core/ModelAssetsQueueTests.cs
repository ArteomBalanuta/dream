using Dream.Rendering.Core;
using Xunit;

namespace Dream.Tests.Rendering.Core;

// The queues that hang on ModelAssets. The queue list is process state and PumpUploads also pumps the
// models, so these run alone.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class ModelAssetsQueueTests
{
    private sealed class FakeQueue : IUploadQueue
    {
        public int Pending { get; set; }

        public int Uploads { get; set; }

        public List<int> Budgets { get; } = [];

        public int PendingCount => Pending;

        public int Pump(int maxUploads)
        {
            Budgets.Add(maxUploads);
            return Uploads;
        }
    }

    [Fact]
    public void Pending_Count_Adds_Every_Attached_Queue()
    {
        int models = ModelAssets.PendingCount;
        FakeQueue first = new() { Pending = 3 };
        FakeQueue second = new() { Pending = 4 };
        try
        {
            ModelAssets.Attach(first);
            ModelAssets.Attach(second);

            Assert.Equal(models + 7, ModelAssets.PendingCount);
        }
        finally
        {
            ModelAssets.Detach(first);
            ModelAssets.Detach(second);
        }

        Assert.Equal(models, ModelAssets.PendingCount);
    }

    [Theory]
    [InlineData(8, 2)]
    [InlineData(2, 2)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void Pump_Uploads_Gives_Each_Queue_At_Most_Two(int maxPerFrame, int expected)
    {
        FakeQueue first = new() { Uploads = 1 };
        FakeQueue second = new() { Uploads = 2 };
        try
        {
            ModelAssets.Attach(first);
            ModelAssets.Attach(second);

            int uploaded = ModelAssets.PumpUploads(maxPerFrame);

            Assert.Equal([expected], first.Budgets);
            Assert.Equal([expected], second.Budgets);
            Assert.True(uploaded >= 3, $"the uploads of the queues are not counted: {uploaded}");
        }
        finally
        {
            ModelAssets.Detach(first);
            ModelAssets.Detach(second);
        }
    }

    [Fact]
    public void A_Queue_Attached_Twice_Counts_Once_And_One_Detach_Removes_It()
    {
        int models = ModelAssets.PendingCount;
        FakeQueue queue = new() { Pending = 5 };
        try
        {
            ModelAssets.Attach(queue);
            ModelAssets.Attach(queue);
            Assert.Equal(models + 5, ModelAssets.PendingCount);
        }
        finally
        {
            ModelAssets.Detach(queue);
        }

        Assert.Equal(models, ModelAssets.PendingCount);
        ModelAssets.PumpUploads(8);
        Assert.Empty(queue.Budgets);
        ModelAssets.Detach(queue);
    }

    [Fact]
    public void Disposing_The_Models_Keeps_The_Queues_Attached()
    {
        FakeQueue queue = new() { Pending = 2 };
        try
        {
            ModelAssets.Attach(queue);

            ModelAssets.DisposeAll();

            Assert.Equal(2, ModelAssets.PendingCount);
        }
        finally
        {
            ModelAssets.Detach(queue);
        }
    }
}
