using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using NUnit.Framework;
using UnityEngine;

// Вход в исследуемое место (PrototypeUIController.TryEnterLocalExploration)
// отказывает месту с ошибками данных — тогда над ним остаётся «?», а войти
// нельзя. Чистка содержания (удалённые диалоги) не должна оставлять места
// Базы локаций со ссылками на пропавшие записи.
public sealed class LocalLocationEntryDataTests
{
    [Test]
    public void EveryLocalLocation_PassesEntryValidation()
    {
        LocalLocationDatabaseAsset database = Resources.Load<LocalLocationDatabaseAsset>(LocalLocationDatabaseAsset.ResourcesPath);
        BattlefieldDatabaseAsset battlefields = Resources.Load<BattlefieldDatabaseAsset>(BattlefieldDatabaseAsset.ResourcesPath);
        DialogueDatabaseAsset dialogues = DialogueDatabaseRuntime.LoadDefaultDatabase();
        Assert.IsNotNull(database);
        Assert.IsNotNull(battlefields);
        Assert.IsNotNull(dialogues);

        List<string> problems = new List<string>();
        foreach (LocalLocationDefinition definition in database.locations)
        {
            if (definition == null || definition.WorldLocationId.StartsWith("__"))
                continue;
            LocationVisualDefinition visual = database.FindVisual(definition.Id);
            problems.AddRange(LocalLocationValidator.Validate(definition, battlefields,
                id => dialogues.FindDialogue(id) != null, null,
                LocationVisualGeometry.BlockedAreas(visual, definition)));
            problems.AddRange(LocationGroundLayout.RuntimeErrors(visual, definition));
        }
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }
}
