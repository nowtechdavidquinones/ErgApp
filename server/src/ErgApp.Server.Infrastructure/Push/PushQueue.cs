using System.Threading.Channels;

using ErgApp.Server.Application.Push;

namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// The notices waiting to be pushed, in memory: a push is best effort, so after a restart the notices are still in
/// the inbox but their pushes are gone. When too many pile up, the oldest are dropped.
/// </summary>
internal sealed class PushQueue(IPushGateway gateway)
{
    private readonly Channel<NoticePush> _waiting = Channel.CreateBounded<NoticePush>(new BoundedChannelOptions(2000)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    });

    /// <summary>Whether anything is pushed at all; when not, nothing is queued.</summary>
    public bool IsOn => gateway.IsEnabled;

    public void Enqueue(NoticePush notice) => _waiting.Writer.TryWrite(notice);

    public ChannelReader<NoticePush> Reader => _waiting.Reader;
}
