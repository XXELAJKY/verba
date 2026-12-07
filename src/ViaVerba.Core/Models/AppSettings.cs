using System;
using System.IO;

namespace ViaVerba.Models;

public class AppSettings
{
    public string MainDictationPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Dictation");
    public string FolderAPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Dictation", "FolderA");
    public string FolderBPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Dictation", "FolderB");
    public string FinishedPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Finished");
    public string ArchivePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Archiv");
    public string TrashPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS", "Trash");
    public int RetentionDays { get; set; } = 30;
    public int SeekStepSeconds { get; set; } = 3;
    public string SelectedMicModel { get; set; } = "RM-4110N (Slide)";
    public string DefaultAuthor { get; set; } = "Autor Test";
    public int SampleRate { get; set; } = 16000;
    public int Channels { get; set; } = 1;
}
