namespace Inventory_Management.Application.Common.Exceptions;

// The request clashed with another one that changed the same data at the same moment.
// Trying again usually works. Mapped to 409.
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}
