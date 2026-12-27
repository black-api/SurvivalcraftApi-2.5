using System;
using System.Collections.Generic;

namespace Game;

public interface IFurnitureSetTable {
    event Action FurnitureSetsChanged;

    List<FurnitureSetRecord> GetFurnitureSetRecords();

    void SetFurnitureSetsFromNetwork(IList<FurnitureSetRecord> records);
}
