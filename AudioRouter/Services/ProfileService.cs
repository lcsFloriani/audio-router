using System.IO;
using System.Text.Json;
using AudioRouter.Models;

namespace AudioRouter.Services;

/// <summary>
/// Service for saving and loading routing profiles
/// </summary>
public class ProfileService
{
    private readonly string _profilesDirectory;
    private readonly JsonSerializerOptions _jsonOptions;

    public ProfileService()
    {
        // Store profiles in AppData/Local/AudioRouter
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _profilesDirectory = Path.Combine(appData, "AudioRouter", "Profiles");
        
        Directory.CreateDirectory(_profilesDirectory);
        
        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
    }

    /// <summary>
    /// Gets all saved profiles
    /// </summary>
    public List<RoutingProfile> GetAllProfiles()
    {
        var profiles = new List<RoutingProfile>();
        
        try
        {
            var files = Directory.GetFiles(_profilesDirectory, "*.json");
            foreach (var file in files)
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var profile = JsonSerializer.Deserialize<RoutingProfile>(json, _jsonOptions);
                    if (profile != null)
                    {
                        profiles.Add(profile);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error loading profile {file}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error reading profiles directory: {ex.Message}");
        }
        
        return profiles.OrderBy(p => p.Name).ToList();
    }

    /// <summary>
    /// Saves a profile (creates new or updates existing)
    /// </summary>
    public void SaveProfile(RoutingProfile profile)
    {
        var fileName = SanitizeFileName(profile.Name) + ".json";
        var filePath = Path.Combine(_profilesDirectory, fileName);
        
        // Check if updating existing profile
        if (File.Exists(filePath))
        {
            profile.ModifiedAt = DateTime.Now;
        }
        else
        {
            profile.CreatedAt = DateTime.Now;
            profile.ModifiedAt = DateTime.Now;
        }
        
        var json = JsonSerializer.Serialize(profile, _jsonOptions);
        File.WriteAllText(filePath, json);
    }

    /// <summary>
    /// Deletes a profile by name
    /// </summary>
    public bool DeleteProfile(string profileName)
    {
        var fileName = SanitizeFileName(profileName) + ".json";
        var filePath = Path.Combine(_profilesDirectory, fileName);
        
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
            return true;
        }
        
        return false;
    }

    /// <summary>
    /// Gets a profile by name
    /// </summary>
    public RoutingProfile? GetProfile(string profileName)
    {
        var fileName = SanitizeFileName(profileName) + ".json";
        var filePath = Path.Combine(_profilesDirectory, fileName);
        
        if (!File.Exists(filePath))
            return null;
        
        try
        {
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<RoutingProfile>(json, _jsonOptions);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Checks if a profile with the given name exists
    /// </summary>
    public bool ProfileExists(string profileName)
    {
        var fileName = SanitizeFileName(profileName) + ".json";
        var filePath = Path.Combine(_profilesDirectory, fileName);
        return File.Exists(filePath);
    }

    /// <summary>
    /// Sanitizes a string to be used as a file name
    /// </summary>
    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sanitized = string.Join("_", name.Split(invalid, StringSplitOptions.RemoveEmptyEntries));
        return sanitized.Trim();
    }
}
