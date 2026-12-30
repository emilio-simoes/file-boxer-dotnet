using FileBoxer.Storage;

namespace FileBoxer.Tests;

public class ClusterAllocatorTests {
    private const long NoLimit = long.MaxValue;

    [Test]
    public void Finds_the_gaps_between_used_clusters() {
        ClusterAllocator allocator = new([new Extent(6, 2), new Extent(1, 2)]);
        Assert.That(allocator.End, Is.EqualTo(8));
        Assert.That(allocator.Used, Is.EqualTo(4));
        Assert.That(allocator.Allocate(3, NoLimit), Is.EqualTo(new[] { new Extent(3, 3) }));
        Assert.That(allocator.Allocate(1, NoLimit), Is.EqualTo(new[] { new Extent(0, 1) }));
        Assert.That(allocator.Allocate(1, NoLimit), Is.EqualTo(new[] { new Extent(8, 1) }));
    }

    [Test]
    public void Overlapping_extents_are_corruption() {
        Assert.That(() => new ClusterAllocator([new Extent(0, 3), new Extent(2, 1)]), Throws.TypeOf<DiskCorruptedException>());
    }

    [Test]
    public void Uses_the_smallest_gap_that_fits() {
        ClusterAllocator allocator = new([new Extent(5, 1), new Extent(8, 1)]);
        Assert.That(allocator.Allocate(2, NoLimit), Is.EqualTo(new[] { new Extent(6, 2) }));
    }

    [Test]
    public void Continues_from_the_previous_part_of_a_file() {
        ClusterAllocator allocator = new([new Extent(2, 1), new Extent(9, 1)]);
        Assert.That(allocator.Allocate(2, NoLimit, 3), Is.EqualTo(new[] { new Extent(3, 2) }));
        Assert.That(allocator.Allocate(2, NoLimit, 5), Is.EqualTo(new[] { new Extent(5, 2) }));
    }

    [Test]
    public void Released_clusters_are_only_reused_after_a_commit() {
        ClusterAllocator allocator = new([new Extent(0, 4)]);
        allocator.Release([new Extent(0, 2)]);
        Assert.That(allocator.Used, Is.EqualTo(2));
        Assert.That(allocator.Allocate(1, NoLimit), Is.EqualTo(new[] { new Extent(4, 1) }));
        allocator.CompleteCommit();
        Assert.That(allocator.Allocate(2, NoLimit), Is.EqualTo(new[] { new Extent(0, 2) }));
    }

    [Test]
    public void Free_clusters_at_the_end_are_given_back() {
        ClusterAllocator allocator = new([new Extent(0, 6)]);
        allocator.Release([new Extent(4, 2)]);
        allocator.Release([new Extent(2, 2)]);
        allocator.CompleteCommit();
        Assert.That(allocator.End, Is.EqualTo(2));
        Assert.That(allocator.Used, Is.EqualTo(2));
    }

    [Test]
    public void Splits_only_when_there_is_no_room_at_the_end() {
        ClusterAllocator allocator = new([new Extent(1, 1), new Extent(4, 1)]);
        Assert.That(allocator.Allocate(5, 7), Is.EqualTo(new[] { new Extent(2, 2), new Extent(0, 1), new Extent(5, 2) }));
        Assert.That(allocator.Allocate(1, 7), Is.Null);
    }

    [Test]
    public void A_failed_allocation_takes_nothing() {
        ClusterAllocator allocator = new([new Extent(1, 1)]);
        Assert.That(allocator.Allocate(5, 4), Is.Null);
        Assert.That(allocator.Used, Is.EqualTo(1));
        Assert.That(allocator.End, Is.EqualTo(2));
    }
}
