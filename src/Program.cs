using AAXClean;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace aaxclean_cli;

internal class Program
{
	private static readonly TextWriter ConsoleText = Console.Error;

	public static async Task<int> Main(string[] args)
	{
		if (args is null || args.Length == 0)
		{
			AaxConversionOptions.PrintUsage();
			return -1;
		}
		try
		{
			var options = AaxConversionOptions.Parse(args);
			return await RunAsync(options);
		}
		catch (Exception ex)
		{
			WriteColoredLine(
				   ("Error", ConsoleColor.Red),
				   (": ", ConsoleColor.White),
				   (ex.Message, ConsoleColor.DarkRed));


			AaxConversionOptions.PrintUsage();
			return await Task.FromResult(-2);
		}
	}

	private static async Task<int> RunAsync(AaxConversionOptions aaxConversionOptions)
	{
		try
		{
			var chapters = aaxConversionOptions.GetUserChapters();
			if (chapters is not null)
				ListChapters("JSON FILE CHAPTERS", chapters);

			DateTime startTime = DateTime.Now;
			var conversionResult = await DoAaxConversionAsync(aaxConversionOptions, chapters);
			if (conversionResult != 0)
				return conversionResult;

			if (aaxConversionOptions.MoovFastStart)
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
				ConsoleText.WriteLine();
				var operation = Mp4File.RelocateMoovAsync(aaxConversionOptions.OutputToFile ?? throw new InvalidOperationException("OutputToFile is null"));
				operation.ConversionProgressUpdate += AaxFile_FastStartProgressUpdate;
				await operation;
			}

			var duration = DateTime.Now - startTime;

			ConsoleText.WriteLine();
			WriteColoredLine(
				("\r\nConversion succeeded!", ConsoleColor.Green),
				($"  Total time: {duration:mm\\:ss\\.ff}", ConsoleColor.White));

			return 0;
		}
		catch (Exception ex)
		{
			ConsoleText.WriteLine();
			WriteColoredLine(
				("Error Converting Book", ConsoleColor.Red),
				(": ", ConsoleColor.White),
				(ex.Message, ConsoleColor.DarkRed));

			return -2;
		}
	}

	private static async Task<int> DoAaxConversionAsync(AaxConversionOptions aaxConversionOptions, Mpeg4Lib.ChapterInfo? chapters)
	{
		ReWriteColored(($"Opening Aax file...", ConsoleColor.White));
		using var aaxFile = aaxConversionOptions.GetInputFile();
		ReWriteColored(($"Aax file opened successfully\r\n", ConsoleColor.Green));

		if (aaxConversionOptions.ListChapters)
		{
			ListChapters("CHAPTER LIST", aaxFile.GetChaptersFromMetadata());
		}

		if (aaxConversionOptions.OutputToFile is null) return -1;

		if (aaxFile is not (AaxFile or DashFile))
		{
			if (aaxFile.FileType is FileType.Mpeg4)
				WriteColoredLine(("ERROR: Cannot convert an unencrypted file", ConsoleColor.Red));
			else
				WriteColoredLine(("ERROR: Cannot convert an encrypted file without keys", ConsoleColor.Red));
			return -3;
		}

		if (aaxConversionOptions.EncryptionKid is null && aaxFile is DashFile dash && dash.Tenc is not null)
		{
			WriteColoredLine(("File Key ID: ", ConsoleColor.White), (dash.Tenc.DefaultKID.ToString("D"), ConsoleColor.Green));
		}

		int chNum = 1;
		var operation
			= aaxConversionOptions.SplitFileByChapters
			? aaxFile.ConvertToMultiMp4aAsync(getChapterInfo(), cb => cb.OutputFile = aaxConversionOptions.GetOutputStream(chNum++))
			: aaxFile.ConvertToMp4aAsync(aaxConversionOptions.GetOutputStream(), chapters);

		operation.ConversionProgressUpdate += AaxFile_ConversionProgressUpdate;

		await operation;
		return 0;

		Mpeg4Lib.ChapterInfo getChapterInfo()
		{
			if (chapters is not null) return chapters;
			var chInfo = aaxFile.GetChaptersFromMetadata();
			if (aaxFile.GetChaptersFromMetadata() is { } c2)
				return c2;
			Mpeg4Lib.ChapterInfo c3 = new Mpeg4Lib.ChapterInfo();
			c3.AddChapter("", aaxFile.Duration);
			return c3;
		}
	}

	private static void ListChapters(string prefix, Mpeg4Lib.ChapterInfo? chInfo)
	{
		if (chInfo is null)
		{
			WriteColoredLine(("Error reading chapters from metadata", ConsoleColor.Red));
			return;
		}

		int maxLen = chInfo.Max(c => c.Title.Length) + 3;

		WriteColoredLine(($"\r\n{prefix}", ConsoleColor.Magenta));

		WritePad('-', maxLen + 67);
		ConsoleText.WriteLine();

		foreach (var ch in chInfo)
		{
			WriteColored(($"\"{ch.Title}\"", ConsoleColor.Yellow));
			WritePad(' ', maxLen - ch.Title.Length);
			WriteColoredLine(
				($"Start", ConsoleColor.Green),
				($" = {(int)ch.StartOffset.TotalHours:D2}:{ch.StartOffset:mm\\:ss\\.fff}, ", ConsoleColor.White),
				($"End", ConsoleColor.Green),
				($" = {(int)ch.EndOffset.TotalHours:D2}:{ch.EndOffset:mm\\:ss\\.fff}, ", ConsoleColor.White),
				($"Duration", ConsoleColor.Green),
				($" = {ch.Duration:hh\\:mm\\:ss\\.fff}", ConsoleColor.White));
		}

		WritePad('-', maxLen + 67);
		ConsoleText.WriteLine();
	}

	private static void AaxFile_ConversionProgressUpdate(object? sender, ConversionProgressEventArgs e)
	{
		ReWriteColored
			(
			("Conversion progress", ConsoleColor.Green),
			($": {e.FractionCompleted,7:P2}    ", ConsoleColor.White),
			("average speed", ConsoleColor.Green),
			($" = {(int)e.ProcessSpeed}x", ConsoleColor.White)
			);
	}

	private static void AaxFile_FastStartProgressUpdate(object? sender, ConversionProgressEventArgs e)
	{
		ReWriteColored
			(
			("Fast start progress", ConsoleColor.Green),
			($": {e.FractionCompleted,7:P2}    ", ConsoleColor.White),
			("average speed", ConsoleColor.Green),
			($" = {(int)e.ProcessSpeed}x", ConsoleColor.White)
			);
	}

	private static void ReWriteColored(params (string str, ConsoleColor color)[] coloredText)
	{
		int textLen = 0;
		ConsoleText.Write("\e[G");
		foreach (var (str, color) in coloredText)
		{
			textLen += str.Length;
			Console.ForegroundColor = color;
			ConsoleText.Write(str);
		}
		Console.ResetColor();
		ConsoleText.Write("\e[K");
	}
	public static void WriteColoredLine(params (string str, ConsoleColor color)[] coloredText)
	{
		WriteColored(coloredText);
		ConsoleText.WriteLine();
	}

	private static void WriteColored(params (string str, ConsoleColor color)[] coloredText)
	{
		foreach (var ct in coloredText)
		{
			Console.ForegroundColor = ct.color;
			ConsoleText.Write(ct.str);
		}
		Console.ResetColor();
	}

	private static void WritePad(char c, int padLen)
	{
		for (int i = 0; i < padLen; i++)
			ConsoleText.Write(c);
	}
}
