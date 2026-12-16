using System.Collections.Generic;

namespace TBGame
{
    /// <summary>检查托管输入并执行配方；有多个匹配配方时由玩家明确选择。</summary>
    public class SynthesisInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            ForgeQueue queue = GameRuntime.ForgeQueue;
            List<ForgeQueue.Recipe> recipes = queue.FindRecipes(Config?.synthesisResultId ?? 0, out string message);
            if (recipes.Count == 0)
            {
                TipPanel.Instance?.ShowSystemTip(message);
                return;
            }
            if (recipes.Count == 1)
            {
                if (queue.Execute(recipes[0], out message)) FinishInteract();
                TipPanel.Instance?.ShowSystemTip(message);
                return;
            }
            GameActionPanel.OpenRecipes(recipes, () => { if (this != null) FinishInteract(); });
        }
    }
}
