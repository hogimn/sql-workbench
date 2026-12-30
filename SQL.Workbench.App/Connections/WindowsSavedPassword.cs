using System.Security.Cryptography;
using System.Text;

namespace SqlWorkbench.Connections;

internal static class WindowsSavedPassword
{
    public static string Read(string protectedPassword)
    {
        try
        {
            byte[] cleartext = ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword), null, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(cleartext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(cleartext);
            }
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            throw new InvalidOperationException("The saved password could not be opened. Enter the password again.", error);
        }
    }

    public static string Protect(string password)
    {
        byte[] cleartext = Encoding.UTF8.GetBytes(password);
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(cleartext, null, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(cleartext);
        }
    }
}
