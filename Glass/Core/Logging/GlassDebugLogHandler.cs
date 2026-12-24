using System;
using System.IO;
using System.Reflection;

namespace Glass.Core.Logging;

///////////////////////////////////////////////////////////////////////////////////////////////
// GlassDebugLogHandler
//
// Writes log messages to the glass.log file in the Logs folder under the
// solution directory.  Manages its own StreamWriter and lock.  The file is created if missing,
// then appended to or overwritten on construction as requested, and flushed on every write
///////////////////////////////////////////////////////////////////////////////////////////////
public class GlassDebugLogHandler : IHandleLogMessages
{
    private StreamWriter? _writer;
    private readonly object _fileLock = new object();
    public const uint DataLogCopies = 5;      // earlier runs kept beside the current file

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // GlassDebugLogHandler (constructor)
    //
    // Opens the named log file in the Logs folder for writing.  Creates the Logs directory if
    // it does not exist.  When append is true, writes are added to the end of any existing file;
    // otherwise any existing file is overwritten, after the files of earlier runs are kept as
    // numbered copies up to keptCopies.
    //
    // basename:    The base name of the file.  Should be placed in the Logs directory.
    // append:      True to keep the file's existing contents, false to overwrite them.
    // keptCopies:  The number of earlier runs to keep as numbered copies when overwriting.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public GlassDebugLogHandler(string basename, bool append = false, uint keptCopies = 0)
    {
        string solutionDirectory = FindSolutionDirectory();
        string logsDirectory = Path.Combine(solutionDirectory, "Logs");
        Directory.CreateDirectory(logsDirectory);

        string logPath = Path.Combine(logsDirectory, basename);

        if (append == false)
        {
            RotateCopies(logPath, keptCopies);
        }
        else
        {
            DebugLog.Write(LogChannel.General, "GlassDebugLogHandler: appending to '" + logPath
                + "', copies not rotated.", LogLevel.Trace);
        }

        _writer = new StreamWriter(logPath, append);
        _writer.AutoFlush = true;

        DebugLog.Write(LogChannel.General, "GlassDebugLogHandler: opened '" + logPath + "', "
            + (append ? "appending" : "overwriting") + ".", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // FindSolutionDirectory
    //
    // Walks up from the executable's directory until a .sln file is found.
    // Throws InvalidOperationException if the solution directory cannot be
    // located.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private string FindSolutionDirectory()
    {
        string? directory = AppContext.BaseDirectory;

        while (directory != null)
        {
            string logsPath = Path.Combine(directory, "Logs");

            if (Directory.Exists(logsPath))
            {
                return directory;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }

        throw new InvalidOperationException(
            "GlassDebugLogHandler: could not locate Logs directory from "
            + AppContext.BaseDirectory);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // RotateCopies
    //
    // Keeps numbered copies of a log file from earlier runs.  The copy with the highest number
    // is deleted, each remaining copy is renamed to the next number up, and the current file
    // becomes copy 1.  A copy is named as the file's name with an underscore and its number
    // before the extension.  When a file cannot be deleted or renamed, an error is logged and
    // the remaining files are left as they are.
    //
    // logPath:     The full path of the current log file.
    // keptCopies:  The number of earlier copies to keep.  Zero keeps none and changes nothing.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void RotateCopies(string logPath, uint keptCopies)
    {
        if (keptCopies == 0)
        {
            DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: 0 copies kept for '"
                + logPath + "', nothing rotated.", LogLevel.Trace);
            return;
        }

        string directory = Path.GetDirectoryName(logPath) ?? string.Empty;
        string copyPrefix = Path.Combine(directory, Path.GetFileNameWithoutExtension(logPath) + "_");
        string extension = Path.GetExtension(logPath);

        try
        {
            string oldestPath = copyPrefix + keptCopies + extension;
            if (File.Exists(oldestPath))
            {
                File.Delete(oldestPath);
                DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: deleted oldest copy '"
                    + oldestPath + "'.", LogLevel.Trace);
            }

            for (uint number = keptCopies; number > 1; number--)
            {
                string sourcePath = copyPrefix + (number - 1) + extension;
                string destinationPath = copyPrefix + number + extension;

                if (File.Exists(sourcePath))
                {
                    File.Move(sourcePath, destinationPath);
                    DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: renamed '"
                        + sourcePath + "' to '" + destinationPath + "'.", LogLevel.Trace);
                }
            }

            if (File.Exists(logPath))
            {
                string firstCopyPath = copyPrefix + "1" + extension;
                File.Move(logPath, firstCopyPath);
                DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: renamed '"
                    + logPath + "' to '" + firstCopyPath + "'.", LogLevel.Trace);
            }
            else
            {
                DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: no current file '"
                    + logPath + "', nothing to make copy 1 from.", LogLevel.Trace);
            }
        }
        catch (IOException exception)
        {
            DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: rotation of '" + logPath
                + "' stopped, a file is in use: " + exception.Message, LogLevel.Error);
        }
        catch (UnauthorizedAccessException exception)
        {
            DebugLog.Write(LogChannel.General, "GlassDebugLogHandler.RotateCopies: rotation of '" + logPath
                + "' stopped, access was denied: " + exception.Message, LogLevel.Error);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Write
    //
    // Writes a message to the glass.log file.  Thread-safe via internal lock.
    //
    // message:  The message text to write (already timestamped by DebugLog)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void Write(string message)
    {
        lock (_fileLock)
        {
            if (_writer != null)
            {
                _writer.WriteLine(message);
                _writer.Flush();
            }
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // Shutdown
    //
    // Flushes and closes the glass.log file.  No further writes will succeed
    // after this call.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void Shutdown()
    {
        lock (_fileLock)
        {
            if (_writer != null)
            {
                _writer.Flush();
                _writer.Close();
                _writer = null;
            }
        }
    }
}