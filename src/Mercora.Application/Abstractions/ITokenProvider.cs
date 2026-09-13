using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface ITokenProvider
{
    string Create(User user);
}