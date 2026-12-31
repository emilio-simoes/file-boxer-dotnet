using FileBoxer.Desktop.Services;

namespace FileBoxer.Desktop.Tests;

public class OpenRequestsTests {
    [Test]
    public async Task Disks_wait_for_the_window_and_open_one_at_a_time() {
        List<string> opened = [];
        TaskCompletionSource password = new();
        OpenRequests requests = new(path => {
            opened.Add(path);
            return path == "first" ? password.Task : Task.CompletedTask;
        });

        await requests.AddAsync(["first", "second"]);
        Assert.That(opened, Is.Empty);

        Task start = requests.StartAsync();
        await requests.AddAsync(["third"]);
        Assert.That(opened, Is.EqualTo(new[] { "first" }));

        password.SetResult();
        await start;
        Assert.That(opened, Is.EqualTo(new[] { "first", "second", "third" }));

        await requests.AddAsync(["fourth"]);
        Assert.That(opened, Has.Count.EqualTo(4));
    }
}
