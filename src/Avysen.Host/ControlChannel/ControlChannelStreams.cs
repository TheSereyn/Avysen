using System.Text;

namespace Avysen.Host.ControlChannel;

/// <summary>The streams the control channel reads from and writes to.</summary>
public sealed class ControlChannelStreams(TextReader input, TextWriter output)
{
    public TextReader Input { get; } = input;

    public TextWriter Output { get; } = TextWriter.Synchronized(output);

    /// <summary>
    /// Takes over the process's standard input and output. Anything else that writes to
    /// <see cref="Console.Out"/> afterwards goes to standard error, so stdout carries only messages.
    /// </summary>
    public static ControlChannelStreams FromStandardStreams()
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var output = new StreamWriter(Console.OpenStandardOutput(), encoding) { AutoFlush = true, NewLine = "\n" };
        var input = new StreamReader(Console.OpenStandardInput(), encoding);

        Console.SetOut(Console.Error);

        return new ControlChannelStreams(input, output);
    }
}
