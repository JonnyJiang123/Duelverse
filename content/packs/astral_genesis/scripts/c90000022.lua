local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
 if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and chkc:IsFaceup() end
 if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
 Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP);Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.operation(e,tp)
 local c=e:GetHandler();local tc=Duel.GetFirstTarget();if not c:IsRelateToEffect(e) or not tc or not tc:IsFaceup() or not tc:IsRelateToEffect(e) then return end
 c:SetCardTarget(tc)
 for _,code in ipairs({EFFECT_CANNOT_ATTACK,EFFECT_CANNOT_CHANGE_POSITION}) do local x=Effect.CreateEffect(c);x:SetType(EFFECT_TYPE_SINGLE);x:SetCode(code);x:SetReset(RESET_EVENT+RESETS_STANDARD);x:SetCondition(s.active);x:SetLabelObject(c);tc:RegisterEffect(x) end
end
function s.active(e) local c=e:GetLabelObject();return c:IsFaceup() and c:IsLocation(LOCATION_SZONE) and c:IsHasCardTarget(e:GetHandler()) end
