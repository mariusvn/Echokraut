using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Echokraut.DataClasses;
using Echokraut.Services;
using Echokraut.Services.GameHooks;
using Echokraut.Tests.GameHooks;
using Echotools.Logging.DataClasses;
using Echotools.Logging.Enums;
using Echotools.Logging.Services;
using Moq;
using Xunit;

namespace Echokraut.Tests;

public class AddonBubbleHelperTests
{
    private readonly Mock<IVoiceMessageProcessor> _processor = new();
    private readonly Mock<ILipSyncHelper> _lipSync = new();

    // Not disposed: its Dispose frees BASS, which has no native library on the test host.
    private AddonBubbleHelper Create() => new(
        _processor.Object, new Mock<ICondition>().Object, new Mock<IClientState>().Object,
        new Mock<IObjectTable>().Object,
        FakeGameHookFactory.Create(new GameHookStatus(), new Dictionary<string, nint> { [AddonBubbleHelper.OpenChatBubbleSig] = 0x30 }),
        new Mock<ILogService>().Object, new Configuration(),
        new Mock<ILuminaService>().Object, new Mock<ISoundHelper>().Object, _lipSync.Object);

    [Fact]
    public async Task Dispatch_ProcessesOnTheCallingThread()
    {
        // The detour runs on the game thread; the speaker's IGameObject may only be read there
        // (Dalamud: "Not on main thread!"), so the line must not be handed to the thread pool.
        _lipSync.Setup(l => l.HoldGameLipsWhile(It.IsAny<string>(), It.IsAny<uint>(), It.IsAny<EKEventId>(), It.IsAny<Func<Task<bool>>>()))
            .Returns((string _, uint _, EKEventId _, Func<Task<bool>> process) => process());
        int? processThread = null;
        _processor.Setup(p => p.ProcessSpeechAsync(It.IsAny<EKEventId>(), It.IsAny<IGameObject?>(), It.IsAny<SeString>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => processThread = Environment.CurrentManagedThreadId)
            .ReturnsAsync(true);
        var name = new SeStringBuilder().AddText("Marchand").Build();

        var task = Create().Dispatch(new EKEventId(1, TextSource.AddonBubble), null, name, "Bienvenue au Bazar de Rubis.", 42);

        Assert.Equal(Environment.CurrentManagedThreadId, processThread); // already ran, before any await
        Assert.True(await task);
        _lipSync.Verify(l => l.HoldGameLipsWhile("Marchand", 42u, It.IsAny<EKEventId>(), It.IsAny<Func<Task<bool>>>()), Times.Once);
        _processor.Verify(p => p.ProcessSpeechAsync(It.IsAny<EKEventId>(), null, name, "Bienvenue au Bazar de Rubis.", ""), Times.Once);
    }
}
