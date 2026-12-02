using AAXClean;
using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace aaxclean_cli;

public partial class AaxConversionOptions
{
	public string? InputFromFile { get; private set; }
	public string? InputFromUrl { get; private set; }
	public List<string> UrlUserAgent { get; private set; } = new();
	public List<Cookie> Cookies { get; private set; } = new();
	public FixedLengthByteString? AudibleActivationBytes { get; private set; }
	public FixedLengthByteString? AudibleKey { get; private set; }
	public FixedLengthByteString? AudibleIV { get; private set; }
	public FixedLengthByteString? EncryptionKid { get; private set; }
	public FixedLengthByteString? EncryptionKey { get; private set; }
	public bool IsDash => EncryptionKid is not null && EncryptionKey is not null;
	public bool IsAaxc => AudibleKey is not null && AudibleIV is not null;
	public List<Chapter> Chapters { get; private set; } = new();
	public string? ChapterInfoFile { get; private set; }
	public string? OutputToFile { get; private set; }
	public bool SplitFileByChapters { get; private set; }
	public bool MoovFastStart { get; private set; }
	public bool ListChapters { get; private set; }
	public int ReturnCode { get; private set; }

	public Mp4File GetInputFile()
	{
		return File.Exists(InputFromFile) ? GetAaxFromFile() : GetAaxFromUrl();
	}

	public Mpeg4Lib.ChapterInfo? GetUserChapters()
	{
		if (Chapters.Count != 0) return GetIndividualChapters();
		else if (File.Exists(ChapterInfoFile)) return GetJsonChapters(ChapterInfoFile);
		return null;
	}

	private Mpeg4Lib.ChapterInfo GetJsonChapters(string chapterFile)
	{
		try
		{
			string json = File.ReadAllText(chapterFile);

			var audible_chInfo = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.ChapterInfo);
			if (audible_chInfo is null || audible_chInfo.Chapters is null || audible_chInfo.Chapters.Length == 0)
				throw new ArgumentException("Chapter info file does not contain any chapters.");

			Array.Sort(audible_chInfo.Chapters, (c1, c2) => c1.StartOffsetMs.CompareTo(c2.StartOffsetMs));

			var chInfo = new Mpeg4Lib.ChapterInfo();

			foreach (var c in audible_chInfo.Chapters)
				chInfo.AddChapter(c.Title, TimeSpan.FromMilliseconds(c.LengthMs));

			return chInfo;
		}
		catch (Exception ex) { throw new ArgumentException("Failed to parse chapter_info json file", ex); }
	}

	private Mpeg4Lib.ChapterInfo GetIndividualChapters()
	{
		var chInfo = new Mpeg4Lib.ChapterInfo();

		foreach (var c in Chapters.OrderBy(c => c.StartOffsetMs))
			chInfo.AddChapter(c.Title, TimeSpan.FromMilliseconds(c.LengthMs));

		return chInfo;
	}

	public Stream GetOutputStream()
	{
		var fullFilename = Path.GetFullPath(OutputToFile!);
		var outDir = Path.GetDirectoryName(fullFilename);
		if (!Directory.Exists(outDir))
			Directory.CreateDirectory(outDir!);
		return File.Open(fullFilename, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
	}

	public Stream GetOutputStream(int chapter)
	{
		var fullFilename = Path.GetFullPath(OutputToFile!);
		var outDir = Path.GetDirectoryName(fullFilename);
		var fileName = Path.GetFileName(fullFilename);
		if (!Directory.Exists(outDir))
			Directory.CreateDirectory(outDir!);
		return File.Open(Path.Combine(outDir!, $"{chapter:d2} - {fileName}"), FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
	}

	private Mp4File GetAaxFromFile()
	{
		var inFile = File.Open(InputFromFile ?? throw new InvalidOperationException("InputFromFile is null"), FileMode.Open, FileAccess.Read, FileShare.Read);
		return OpenStream(inFile, inFile.Length);
	}

	private Mp4File GetAaxFromUrl()
	{
		var nfs = new NetworkStream(InputFromUrl ?? throw new InvalidOperationException("InputFromUrl is null"), UrlUserAgent, Cookies);
		return OpenStream(nfs, nfs.Length);
	}

	private Mp4File OpenStream(Stream stream, long length)
	{
		if (EncryptionKey?.Bytes is { } ek)
		{
			var dashFile = new DashFile(stream, length);
			dashFile.SetDecryptionKey(EncryptionKid?.Bytes, ek);
			return dashFile;
		}
		else if(AudibleKey?.Bytes is { } ak && AudibleIV?.Bytes is { } iv)
		{
			var aaxFile = new AaxFile(stream, length);
			aaxFile.SetDecryptionKey(ak, iv);
			return aaxFile;
		}
		else if (AudibleActivationBytes?.Bytes is { } ab)
		{
			var aaxFile = new AaxFile(stream, length);
			aaxFile.SetDecryptionKey(ab);
			return aaxFile;
		}
		else
		{
			return new Mp4File(stream, length);
		}
	}
}
