using System.Collections.Generic;

namespace Game;

public interface IDisplayStateSink {
    void SetLevels(IList<DisplayState> levels);

    void Clear();
}
