using System;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     One parameter that reports the MMD state of the avatar: it is 1 while the avatar is not in an MMD world and
    ///     0 in one. The type says what the parameter means to the avatar; the build makes the FX controller parameter a
    ///     float either way, because the state is written as a float curve.
    /// </summary>
    [Serializable]
    public class MmdLayerFixParameter
    {
        [SerializeField] private string paramName = "";
        [SerializeField] private ParamData.Type paramType = ParamData.Type.Float;

        public MmdLayerFixParameter()
        {
        }

        public MmdLayerFixParameter(string paramName, ParamData.Type paramType = ParamData.Type.Float)
        {
            this.paramName = paramName;
            this.paramType = paramType;
        }

        public string ParamName => paramName;
        public ParamData.Type ParamType => paramType;
    }
}
