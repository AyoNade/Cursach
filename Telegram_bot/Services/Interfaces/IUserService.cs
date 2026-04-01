using database.Models;

namespace Services.Interfaces
{
    public interface IUserService
    {
        public Task<User> Add(User user);
        public Task<User> Edit(User user);
        public Task<User> Delete(User user);
    }
}
