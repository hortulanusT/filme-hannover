namespace backend;

public static partial class Constants
{
	public static readonly TimeSpan AverageMovieRuntime = TimeSpan.FromMinutes(100);

	/// <summary>
	/// Everything below this runtime in minutes is a short film.
	/// </summary>
	public const int MinimumFeatureRuntime = 40;
}
