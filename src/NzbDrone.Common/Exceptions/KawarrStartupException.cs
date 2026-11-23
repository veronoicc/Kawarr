using System;

namespace NzbDrone.Common.Exceptions
{
    public class KawarrStartupException : NzbDroneException
    {
        public KawarrStartupException(string message, params object[] args)
            : base("Kawarr failed to start: " + string.Format(message, args))
        {
        }

        public KawarrStartupException(string message)
            : base("Kawarr failed to start: " + message)
        {
        }

        public KawarrStartupException()
            : base("Kawarr failed to start")
        {
        }

        public KawarrStartupException(Exception innerException, string message, params object[] args)
            : base("Kawarr failed to start: " + string.Format(message, args), innerException)
        {
        }

        public KawarrStartupException(Exception innerException, string message)
            : base("Kawarr failed to start: " + message, innerException)
        {
        }

        public KawarrStartupException(Exception innerException)
            : base("Kawarr failed to start: " + innerException.Message)
        {
        }
    }
}
