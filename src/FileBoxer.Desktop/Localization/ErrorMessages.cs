namespace FileBoxer.Desktop.Localization;

/// <summary>Explains errors in the current language.</summary>
internal static class ErrorMessages {
    public static string Describe(Exception exception) {
        return exception switch {
            InvalidPasswordException { PasswordMissing: true } => Localizer.Get("ErrorPasswordMissing"),
            InvalidPasswordException                           => Localizer.Get("ErrorPasswordWrong"),
            DiskFullException                                  => Localizer.Get("ErrorDiskFull"),
            EntryAlreadyExistsException e                      => Localizer.Get("ErrorAlreadyExists", e.Path),
            HostFileExistsException e                          => Localizer.Get("ErrorAlreadyExists", e.Path),
            EntryNotFoundException e                           => Localizer.Get("ErrorNotFound", e.Path),
            FileNotFoundException e                            => Localizer.Get("ErrorNotFound", e.FileName),
            ReadOnlyEntryException e                           => Localizer.Get("ErrorReadOnly", e.Path),
            InvalidEntryPathException                          => Localizer.Get("ErrorInvalidName"),
            InvalidDiskFormatException                         => Localizer.Get("ErrorNotADisk"),
            UnsupportedDiskVersionException                    => Localizer.Get("ErrorUnsupportedVersion"),
            DiskCorruptedException                             => Localizer.Get("ErrorDamaged"),
            InvalidDiskOperationException                      => Localizer.Get("ErrorInvalidOperation"),
            UnauthorizedAccessException                        => Localizer.Get("ErrorAccessDenied"),
            _                                                  => Localizer.Get("ErrorOther", exception.Message)
        };
    }

    /// <summary>Checks whether an error is part of normal use, instead of a mistake in the application.</summary>
    public static bool IsExpected(Exception exception) {
        return exception is IOException or UnauthorizedAccessException;
    }
}
