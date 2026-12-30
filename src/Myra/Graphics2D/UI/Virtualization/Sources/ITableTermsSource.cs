#nullable enable

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// A source that can say which values one of its columns actually holds, for a filter offering a list
	/// to pick from rather than a box to type in.
	/// </summary>
	/// <remarks>
	/// Separate from <see cref="ITableSource{T}"/> because not every source can answer: a paged remote one
	/// holds a window, not a population, and would have to be asked a question of its own. A source that
	/// cannot simply does not implement this, which is a thing a pane can test for - rather than a method
	/// on every source that quietly returns nothing.
	/// </remarks>
	/// <typeparam name="T">Row type the source holds.</typeparam>
	public interface ITableTermsSource<T>
	{
		/// <summary>The distinct values <paramref name="column"/> holds across the source.</summary>
		/// <param name="column">Column to read.</param>
		/// <param name="token">Cancels the walk.</param>
		/// <returns>The values, each appearing once.</returns>
		/// <exception cref="System.ArgumentNullException"><paramref name="column"/> is null.</exception>
		ValueTask<IReadOnlyList<object?>> GetTermsAsync(TableColumn<T> column, CancellationToken token);
	}
}
