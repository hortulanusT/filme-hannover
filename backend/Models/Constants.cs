namespace backend;

public static partial class Constants
{
	/// <summary>
	/// Only used to estimate the end of a showing, if the runtime of the movie is unknown.
	/// </summary>
	public static readonly TimeSpan AverageMovieRuntime = TimeSpan.FromMinutes(100);

	/// <summary>
	/// Everything below this runtime in minutes is a short film.
	/// </summary>
	public const int MinimumFeatureRuntime = 40;
}
