using database;
using database.Models;
using Services.Interfaces;

namespace Services.Services
{

    public class UserService : IUserService
    {
        private readonly Appdatabase _context;
        public UserService(Appdatabase ken) 
        {
            _context = ken; 
        }
        public async Task<User> Add(User user)
        {
            var user2 = await _context.Users.AddAsync(user);
            await _context.SaveChangesAsync();
            return user2.Entity;
        }

        public Task<User> Delete(User user)
        {
            throw new NotImplementedException();
        }

        public Task<User> Edit(User user)
        {
            throw new NotImplementedException();
        }
    }
}
