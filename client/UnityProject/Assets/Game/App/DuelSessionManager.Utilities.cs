using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Duelverse.App
{
    public sealed partial class DuelSessionManager
    {
        private static uint[] Shuffle(uint[] cards, System.Random random)
        {
            for (int i = cards.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1); uint value = cards[i]; cards[i] = cards[j]; cards[j] = value;
            }
            return cards;
        }
        private static T Require<T>() where T : UnityEngine.Object
        {
            var value = UnityEngine.Object.FindFirstObjectByType<T>();
            if (value == null) throw new InvalidOperationException("Arena component missing: " + typeof(T).Name);
            return value;
        }
        private static string CommandLineValue(string name)
        {
            var args=Environment.GetCommandLineArgs();
            for(int index=0;index<args.Length-1;index++)
                if(args[index]==name)return args[index+1];
            return null;
        }
    }
}
